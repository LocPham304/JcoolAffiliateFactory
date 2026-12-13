using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Web;
using AffiliateFactory.Application.Services;
using AffiliateFactory.Core.Contracts;
using AffiliateFactory.Core.Enums;
using AffiliateFactory.Infrastructure.Configuration;
using AffiliateFactory.Infrastructure.Logging;
using AffiliateFactory.Infrastructure.Persistence;
using AffiliateFactory.Infrastructure.Providers;
using AffiliateFactory.Infrastructure.Security;
using Microsoft.Data.Sqlite;
using Xunit;

namespace AffiliateFactory.Integration.Tests;

// Mocked HTTP tests verifying AccountManagerService state transitions, DPAPI security, OAuth flows, cancellation & restart persistence.
public sealed class AccountManagerTests : IDisposable
{
    private readonly DirectoryInfo tempDir = Directory.CreateTempSubdirectory("jcool-t04-");
    private readonly StoragePaths paths;

    public AccountManagerTests() => paths = StoragePaths.CreateForDirectory(tempDir.FullName);

    [Fact]
    public async Task GeminiLifecycleTransitionsStatesEncryptsKeyDiscoversModelsAndPersistsAcrossRestart()
    {
        var redactor = new SensitiveDataRedactor();
        var factory = new SqliteConnectionFactory(paths.DatabasePath);
        await new SqliteDatabaseInitializer(factory, TimeProvider.System).InitializeAsync();
        var repo = new SqliteAppRepository(factory, redactor);
        var creds = new DpapiCredentialStore(paths.CredentialDirectory);
        var aiStore = new DpapiAiStateStore(paths.AiStateDirectory);

        var fakeKey1 = "AIzaSyFakeKeyOneForT04LifecycleTest123456";
        var fakeKey2 = "AIzaSyFakeKeyTwoForT04ReplaceTest78901234";

        var modelQueue = new Queue<HttpResponseMessage>([
            // First test: gemini-3.5-flash-lite is available
            new(HttpStatusCode.OK)
            {
                Content = JsonContent.Create(new
                {
                    models = new[]
                    {
                        new { name = "models/gemini-3.5-flash-lite", supportedGenerationMethods = new[] { "generateContent" } },
                        new { name = "models/gemini-3.8-flash", supportedGenerationMethods = new[] { "generateContent" } }
                    }
                })
            },
            // Second test after key replacement: 3.5-flash-lite NOT available -> falls back dynamically to 3.1-flash-lite
            new(HttpStatusCode.OK)
            {
                Content = JsonContent.Create(new
                {
                    models = new[]
                    {
                        new { name = "models/gemini-3.1-flash-lite", supportedGenerationMethods = new[] { "generateContent" } }
                    }
                })
            }
        ]);

        using var gemini = new GeminiProvider(creds, aiStore, TimeProvider.System, new StubHttp(_ => modelQueue.Dequeue()));
        using var threads = new ThreadsClient(creds, new StubHttp(_ => new(HttpStatusCode.OK)));
        using var fb = new FacebookClient(creds, new StubHttp(_ => new(HttpStatusCode.OK)));
        var manager = new AccountManagerService(repo, creds, aiStore, gemini, threads, fb, redactor, TimeProvider.System);

        // 1. Missing credential -> NotConfigured
        var before = await manager.GetGeminiSnapshotAsync();
        Assert.Equal(ConnectionStatus.NotConfigured, before.Status);
        var missingTest = await manager.TestGeminiConnectionAsync();
        Assert.False(missingTest.Success);
        Assert.Equal(ConnectionStatus.NotConfigured, missingTest.Status);

        // 2. Save key -> Configured (NOT Connected yet!) and DPAPI encrypted on disk
        await manager.SaveGeminiApiKeyAsync(fakeKey1);
        var configured = await manager.GetGeminiSnapshotAsync();
        Assert.Equal(ConnectionStatus.Configured, configured.Status);
        Assert.True(configured.HasApiKey);
        Assert.Null(configured.LastVerifiedUtc);
        Assert.DoesNotContain(fakeKey1, Encoding.UTF8.GetString(File.ReadAllBytes(creds.VaultFilePath)));
        SqliteConnection.ClearAllPools();
        Assert.DoesNotContain(fakeKey1, Encoding.UTF8.GetString(File.ReadAllBytes(paths.DatabasePath)));

        // 3. Test Connection -> Connected + prefers gemini-3.5-flash-lite
        var ok1 = await manager.TestGeminiConnectionAsync();
        Assert.True(ok1.Success);
        Assert.Equal(ConnectionStatus.Connected, ok1.Status);
        Assert.Equal("gemini-3.5-flash-lite", ok1.RecommendedModel);
        Assert.NotNull(ok1.VerifiedUtc);

        // 4. Replace key -> resets to Configured, then Test Connection picks available model dynamically
        await manager.SaveGeminiApiKeyAsync(fakeKey2);
        Assert.Equal(ConnectionStatus.Configured, (await manager.GetGeminiSnapshotAsync()).Status);
        var ok2 = await manager.TestGeminiConnectionAsync();
        Assert.True(ok2.Success);
        Assert.Equal("gemini-3.1-flash-lite", ok2.RecommendedModel);

        await manager.SaveGeminiSettingsAsync("gemini-3.1-flash-lite", 15, 35_000, freeTierConfirmed: true);

        // 5. Simulate restart with fresh service instances pointing at same SQLite + DPAPI
        var repo2 = new SqliteAppRepository(new SqliteConnectionFactory(paths.DatabasePath), redactor);
        var creds2 = new DpapiCredentialStore(paths.CredentialDirectory);
        var aiStore2 = new DpapiAiStateStore(paths.AiStateDirectory);
        using var gemini2 = new GeminiProvider(creds2, aiStore2, TimeProvider.System, new StubHttp(_ => new(HttpStatusCode.OK)));
        var manager2 = new AccountManagerService(repo2, creds2, aiStore2, gemini2, threads, fb, redactor, TimeProvider.System);

        var persisted = await manager2.GetGeminiSnapshotAsync();
        Assert.Equal(ConnectionStatus.Connected, persisted.Status);
        Assert.True(persisted.HasApiKey);
        Assert.Equal("gemini-3.1-flash-lite", persisted.SelectedModel);
        Assert.Equal(15, persisted.DailyCallLimit);
        Assert.Equal(35_000, persisted.DailyTokenLimit);
        Assert.True(persisted.FreeTierConfirmed);
        Assert.NotNull(persisted.LastVerifiedUtc);

        // 6. Remove key -> NotConfigured
        await manager2.RemoveGeminiApiKeyAsync();
        var removed = await manager2.GetGeminiSnapshotAsync();
        Assert.Equal(ConnectionStatus.NotConfigured, removed.Status);
        Assert.False(removed.HasApiKey);
    }

    [Fact]
    public async Task InvalidGeminiKeyCancellationAndRedactionAreHandledSafely()
    {
        var redactor = new SensitiveDataRedactor();
        var factory = new SqliteConnectionFactory(paths.DatabasePath);
        await new SqliteDatabaseInitializer(factory, TimeProvider.System).InitializeAsync();
        var repo = new SqliteAppRepository(factory, redactor);
        var creds = new DpapiCredentialStore(paths.CredentialDirectory);
        var aiStore = new DpapiAiStateStore(paths.AiStateDirectory);

        var revokedKey = "AIzaSyRevokedKeyForT04ErrorTest123456789";
        using var geminiRevoked = new GeminiProvider(creds, aiStore, TimeProvider.System, new StubHttp(_ =>
            new(HttpStatusCode.BadRequest)
            {
                Content = JsonContent.Create(new
                {
                    error = new { message = "invalid " + revokedKey, details = new[] { new { reason = "API_KEY_REVOKED" } } }
                })
            }));
        using var threads = new ThreadsClient(creds, new StubHttp(_ => new(HttpStatusCode.OK)));
        using var fb = new FacebookClient(creds, new StubHttp(_ => new(HttpStatusCode.OK)));
        var manager = new AccountManagerService(repo, creds, aiStore, geminiRevoked, threads, fb, redactor, TimeProvider.System);

        await manager.SaveGeminiApiKeyAsync(revokedKey);
        var failed = await manager.TestGeminiConnectionAsync();
        Assert.False(failed.Success);
        Assert.Equal(ConnectionStatus.Expired, failed.Status);
        Assert.DoesNotContain(revokedKey, failed.Message);

        var logs = await repo.GetRecentActivityLogsAsync(10);
        Assert.All(logs, log => Assert.DoesNotContain(revokedKey, log.Message));

        // Cancellation restores Configured status cleanly
        using var slowGemini = new GeminiProvider(creds, aiStore, TimeProvider.System, new AsyncStubHttp(async (_, ct) =>
        {
            await Task.Delay(TimeSpan.FromSeconds(10), ct);
            return new HttpResponseMessage(HttpStatusCode.OK);
        }));
        var cancelManager = new AccountManagerService(repo, creds, aiStore, slowGemini, threads, fb, redactor, TimeProvider.System);
        await cancelManager.SaveGeminiApiKeyAsync(revokedKey);
        using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(40));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => cancelManager.TestGeminiConnectionAsync(cts.Token));
        Assert.Equal(ConnectionStatus.Configured, (await cancelManager.GetGeminiSnapshotAsync()).Status);
    }

    [Fact]
    public async Task ThreadsFacebookAndMuasamAccountWorkflowsRespectPermissionsExpiryAndManualOnly()
    {
        var redactor = new SensitiveDataRedactor();
        var factory = new SqliteConnectionFactory(paths.DatabasePath);
        await new SqliteDatabaseInitializer(factory, TimeProvider.System).InitializeAsync();
        var repo = new SqliteAppRepository(factory, redactor);
        var creds = new DpapiCredentialStore(paths.CredentialDirectory);
        var aiStore = new DpapiAiStateStore(paths.AiStateDirectory);

        var threadsToken = Convert.ToHexString(RandomNumberGenerator.GetBytes(20));
        var fbPageToken = Convert.ToHexString(RandomNumberGenerator.GetBytes(20));
        var fbUserToken = Convert.ToHexString(RandomNumberGenerator.GetBytes(20));

        var threadsQueue = new Queue<HttpResponseMessage>([
            new(HttpStatusCode.OK) { Content = JsonContent.Create(new { access_token = threadsToken, user_id = 777, expires_in = 3600 }) },
            new(HttpStatusCode.OK) { Content = JsonContent.Create(new { id = "777", username = "jcool_test" }) },
            new(HttpStatusCode.Unauthorized) { Content = JsonContent.Create(new { error = new { code = 190 } }) }
        ]);
        var fbQueue = new Queue<HttpResponseMessage>([
            new(HttpStatusCode.OK)
            {
                Content = JsonContent.Create(new
                {
                    data = new[]
                    {
                        new { id = "888", name = "Test Page Allowed", access_token = fbPageToken, tasks = new[] { "CREATE_CONTENT", "ANALYZE" } },
                        new { id = "889", name = "Read Only Page", access_token = "ignored", tasks = new[] { "ANALYZE" } }
                    }
                })
            },
            new(HttpStatusCode.OK)
            {
                Content = JsonContent.Create(new
                {
                    data = new[]
                    {
                        new { permission = "pages_show_list", status = "granted" },
                        new { permission = "pages_read_engagement", status = "granted" },
                        new { permission = "pages_manage_posts", status = "granted" }
                    }
                })
            },
            new(HttpStatusCode.OK) { Content = JsonContent.Create(new { id = "888", name = "Test Page Allowed" }) },
            new(HttpStatusCode.OK) { Content = JsonContent.Create(new { success = true }) }
        ]);

        using var gemini = new GeminiProvider(creds, aiStore, TimeProvider.System, new StubHttp(_ => new(HttpStatusCode.OK)));
        using var threads = new ThreadsClient(creds, new StubHttp(_ => threadsQueue.Dequeue()));
        using var fb = new FacebookClient(creds, new StubHttp(_ => fbQueue.Dequeue()));
        var manager = new AccountManagerService(repo, creds, aiStore, gemini, threads, fb, redactor, TimeProvider.System);

        // Muasam.pro stays strictly ManualOnly
        await manager.SaveMuasamProConfigurationAsync(true, "Chờ xác nhận nhà cung cấp");
        var muasam = await manager.GetMuasamProSnapshotAsync();
        Assert.Equal(ConnectionStatus.ManualOnly, muasam.Status);
        Assert.Equal("Chờ xác nhận nhà cung cấp", muasam.Notes);

        // Threads OAuth with State -> Connected -> Expired on 401 -> Disconnect
        var session = await manager.BeginThreadsOAuthAsync("123456", "https://example.invalid/threads/cb");
        Assert.DoesNotContain("code_challenge=", session.AuthorizationUrl);
        var optIn = new ThreadsLogin("123456", session.RedirectUri, usePkce: true);
        Assert.Contains("code_challenge=", optIn.AuthorizationUrl);
        Assert.Contains("code_challenge_method=S256", optIn.AuthorizationUrl);
        var state = HttpUtility.ParseQueryString(new Uri(session.AuthorizationUrl).Query)["state"];
        var target = await manager.CompleteThreadsOAuthAsync(session, $"https://example.invalid/threads/cb?code=abc&state={state}", "app-secret", default);
        Assert.Equal("777", target.Id);
        Assert.Equal(ConnectionStatus.Connected, (await manager.GetAllAccountsAsync()).First(a => a.Platform == PlatformType.Threads).Status);

        var expiredCheck = await manager.VerifyThreadsConnectionAsync();
        Assert.Equal(ConnectionStatus.Expired, expiredCheck.Status);
        var threadsDisc = await manager.DisconnectThreadsAsync();
        Assert.True(threadsDisc.LocalCleared);
        Assert.Null(creds.ReadGrant(SocialChannel.Threads));

        // Facebook Page discovery -> missing permission rejected -> valid Page connected using Page Token only -> Revoke
        var discovery = await manager.DiscoverFacebookPagesAsync(fbUserToken);
        Assert.Equal(2, discovery.Pages.Count);
        Assert.Equal(3, discovery.Permissions.Count);
        Assert.Null(creds.ReadGrant(SocialChannel.Facebook)); // User token NEVER saved!

        var readOnlyPage = discovery.Pages.Single(p => p.Id == "889");
        await Assert.ThrowsAsync<MetaException>(() => manager.ConnectFacebookPageAsync(readOnlyPage, 60));
        Assert.Equal(ConnectionStatus.PermissionRequired, (await manager.GetAllAccountsAsync()).First(a => a.Platform == PlatformType.Facebook).Status);

        var allowedPage = discovery.Pages.Single(p => p.Id == "888");
        var fbTarget = await manager.ConnectFacebookPageAsync(allowedPage, 60);
        Assert.Equal("888", fbTarget.Id);
        Assert.Equal(fbPageToken, creds.ReadGrant(SocialChannel.Facebook)?.Token);
        Assert.Equal(ConnectionStatus.Connected, (await manager.GetAllAccountsAsync()).First(a => a.Platform == PlatformType.Facebook).Status);

        var fbDisc = await manager.DisconnectFacebookAsync();
        Assert.True(fbDisc.LocalCleared);
        Assert.True(fbDisc.RemoteRevoked);
        Assert.Null(creds.ReadGrant(SocialChannel.Facebook));
    }

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        if (tempDir.Exists)
            tempDir.Delete(recursive: true);
    }

    private sealed class StubHttp(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) =>
            Task.FromResult(respond(request));
    }

    private sealed class AsyncStubHttp(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> respond) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) =>
            respond(request, ct);
    }
}
