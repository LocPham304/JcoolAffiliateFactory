using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using AffiliateFactory.Application.Services;
using AffiliateFactory.Core.Contracts;
using AffiliateFactory.Core.Entities;
using AffiliateFactory.Core.Enums;
using AffiliateFactory.Desktop;
using AffiliateFactory.Desktop.Navigation;
using AffiliateFactory.Desktop.ViewModels;
using AffiliateFactory.Infrastructure.Configuration;
using AffiliateFactory.Infrastructure.Logging;
using AffiliateFactory.Infrastructure.Persistence;
using AffiliateFactory.Infrastructure.Providers;
using AffiliateFactory.Infrastructure.Security;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace AffiliateFactory.Integration.Tests;

public sealed class FoundationIntegrationTests : IDisposable
{
    private readonly DirectoryInfo tempDir = Directory.CreateTempSubdirectory("jcool-t02-");
    private readonly StoragePaths paths;

    public FoundationIntegrationTests() => paths = StoragePaths.CreateForDirectory(tempDir.FullName);

    [Fact]
    public async Task DependencyInjectionHostInitializesDatabaseAndPersistsAcrossRestart()
    {
        using (var host1 = App.BuildHost(paths))
        {
            var bootstrap = host1.Services.GetRequiredService<AppBootstrapService>();
            var nav = host1.Services.GetRequiredService<INavigationService>();
            var vm = host1.Services.GetRequiredService<MainWindowViewModel>();
            var worker = host1.Services.GetRequiredService<IWorkerCoordinator>();
            var affiliate = host1.Services.GetRequiredService<IAffiliateProvider>();

            Assert.NotNull(nav);
            Assert.NotNull(vm);
            Assert.Equal(WorkerJobState.Idle, worker.GetStatus().State);
            Assert.Contains("ManualOnly", affiliate.Name);

            var snap1 = await bootstrap.InitializeAsync();
            Assert.Equal(1, snap1.StartupCount);
            Assert.Equal("gemini-3.5-flash-lite", snap1.PreferredModel);
            Assert.Equal(20, snap1.DailyCallLimit);
            Assert.Equal(50_000, snap1.DailyTokenLimit);
            Assert.Contains("001_InitialSchema", snap1.AppliedMigrations);
            Assert.Equal(4, snap1.Summary.Accounts);

            var repo = host1.Services.GetRequiredService<IAppRepository>();
            var now = DateTimeOffset.UtcNow;
            var product = new Product("prod-1", "shopee-vn-1-2", "Shopee", "https://shopee.vn/product/1/2",
                "móc treo Inochi", "Home", null, MetadataStatus.ManualVerified, null, now, now);
            await repo.UpsertProductAsync(product);
            await repo.UpsertAffiliateLinkAsync(new AffiliateLink("link-1", "prod-1", "MuasamPro",
                product.SourceUrl, "https://example.invalid/aff", 4.75m, 12500.50m,
                AttributionStatus.ManualOnly, EligibilityStatus.Blocked, now, now));

            var review = host1.Services.GetRequiredService<DraftReviewService>();
            var draft = await review.StageDraftAsync("prod-1", SocialChannel.Threads, "Giới thiệu",
                "Gợi ý móc treo Inochi", DraftReviewService.DefaultDisclosure, null, null, isDryRun: true, default);
            var reviewed = await review.ApplyDryRunReviewAsync(draft.Id, "APPROVE " + draft.ContentDigestSha256, default);
            Assert.Equal(ReviewStatus.ApprovedDryOnly, reviewed.ReviewStatus);

            var opp = new Opportunity("opp-1", OpportunitySourceType.ManualPrompt, null,
                "Cần gợi ý móc treo quần áo", OpportunityIntent.Shopping, "prod-1", OpportunityStatus.Drafted, now, now);
            await repo.UpsertOpportunityAsync(opp);
            await repo.UpsertReplyDraftAsync(new ReplyDraft("rep-1", "opp-1", "prod-1", SocialChannel.Threads,
                "Bạn thử tham khảo móc treo Inochi nhé.", DraftReviewService.DefaultDisclosure, "DIGEST",
                ReviewStatus.Pending, null, now, now));
            await repo.UpsertAiUsageAsync(new AiUsageRecord("u-1", "Gemini", "gemini-3.5-flash-lite", "2026-12-12",
                5, 2, 1, 500, 400, 0, 900, 0, false, null, now));
        }

        // Reopen fresh host pointing at the same SQLite database (simulated restart)
        using (var host2 = App.BuildHost(paths))
        {
            var bootstrap2 = host2.Services.GetRequiredService<AppBootstrapService>();
            var snap2 = await bootstrap2.InitializeAsync();
            Assert.Equal(2, snap2.StartupCount);
            Assert.Equal(7, snap2.AppliedMigrations.Count);
            Assert.Contains("006_ThreadsPublisher", snap2.AppliedMigrations);
            Assert.Contains("005_ProductScoring", snap2.AppliedMigrations);
            Assert.Contains("001_InitialSchema", snap2.AppliedMigrations);
            Assert.Contains("002_ProductCatalogAndAffiliateLinks", snap2.AppliedMigrations);
            Assert.Contains("003_ContentStudioDrafts", snap2.AppliedMigrations);
            Assert.Contains("004_ProductDiscovery", snap2.AppliedMigrations);
            Assert.Equal(1, snap2.Summary.Products);
            Assert.Equal(1, snap2.Summary.AffiliateLinks);
            Assert.Equal(1, snap2.Summary.ContentDrafts);
            Assert.Equal(1, snap2.Summary.Opportunities);
            Assert.Equal(1, snap2.Summary.ReplyDrafts);
            Assert.Equal(1, snap2.Summary.AiUsageRecords);

            var repo2 = host2.Services.GetRequiredService<IAppRepository>();
            var loadedLinks = await repo2.GetAffiliateLinksByProductAsync("prod-1");
            Assert.Single(loadedLinks);
            Assert.Equal(4.75m, loadedLinks[0].CommissionPercent);
            Assert.Equal(12500.50m, loadedLinks[0].EstimatedCommissionVnd);

            var drafts = await repo2.GetContentDraftsAsync();
            Assert.Equal(ReviewStatus.ApprovedDryOnly, drafts[0].ReviewStatus);

            var usage = await repo2.GetAiUsageAsync("Gemini", "2026-12-12");
            Assert.NotNull(usage);
            Assert.Equal(900, usage!.TotalTokens);
        }
    }

    [Fact]
    public void DpapiCredentialStoreEncryptsReplacesRemovesAndHandlesCorruptFilesSafely()
    {
        var store = new DpapiCredentialStore(paths.CredentialDirectory);
        var secret1 = "AIzaTestFakeSecretValue1234567890ABCDEF";
        var secret2 = "AIzaReplacementSecretValue0987654321XYZ";
        var oauthToken = Convert.ToHexString(RandomNumberGenerator.GetBytes(24));

        Assert.False(store.HasSecret(IntegrationStatusService.GeminiApiKeyName));

        store.WriteSecret(IntegrationStatusService.GeminiApiKeyName, secret1);
        store.WriteGrant(SocialChannel.Threads, new SocialGrant
        {
            Token = oauthToken,
            ExpiresUtc = DateTimeOffset.UtcNow.AddMinutes(30)
        });

        var cipherBytes = File.ReadAllBytes(store.VaultFilePath);
        var cipherText = Encoding.UTF8.GetString(cipherBytes);
        Assert.DoesNotContain(secret1, cipherText);
        Assert.DoesNotContain(oauthToken, cipherText);

        // Fresh instance decrypts properly
        var reopened = new DpapiCredentialStore(paths.CredentialDirectory);
        Assert.Equal(secret1, reopened.ReadSecret(IntegrationStatusService.GeminiApiKeyName));
        Assert.Equal(oauthToken, reopened.ReadGrant(SocialChannel.Threads)?.Token);

        // Replace and remove
        reopened.WriteSecret(IntegrationStatusService.GeminiApiKeyName, secret2);
        Assert.Equal(secret2, reopened.ReadSecret(IntegrationStatusService.GeminiApiKeyName));
        reopened.RemoveSecret(IntegrationStatusService.GeminiApiKeyName);
        Assert.Null(reopened.ReadSecret(IntegrationStatusService.GeminiApiKeyName));

        // Corrupted vault fails safely without throwing on read and recovers on new write
        File.WriteAllBytes(store.VaultFilePath, [0x01, 0x02, 0x03, 0x04]);
        Assert.Null(reopened.ReadSecret(IntegrationStatusService.GeminiApiKeyName));
        reopened.WriteSecret(IntegrationStatusService.GeminiApiKeyName, secret2);
        Assert.Equal(secret2, reopened.ReadSecret(IntegrationStatusService.GeminiApiKeyName));
    }

    [Fact]
    public async Task RedactsSecretsInSerilogLogFilesAndSqliteActivityLogs()
    {
        var redactor = new SensitiveDataRedactor();
        var fakeGoogleKey = "AIzaSyFakeKeyForRedactionTest1234567890";
        var fakeMetaToken = "EAABFakeMetaAccessToken1234567890ABCDEFGH";
        var raw = $"x-goog-api-key: {fakeGoogleKey} | Authorization: Bearer {fakeMetaToken} | client_secret=supersecret123 | Cookie: sid=abc999";

        var sanitized = redactor.Redact(raw);
        Assert.DoesNotContain(fakeGoogleKey, sanitized);
        Assert.DoesNotContain(fakeMetaToken, sanitized);
        Assert.DoesNotContain("supersecret123", sanitized);
        Assert.DoesNotContain("sid=abc999", sanitized);
        Assert.Contains("[REDACTED]", sanitized);

        using (var logger = LoggingSetup.CreateLogger(paths.LogDirectory, redactor))
        {
            logger.Information("Testing redaction {Payload}", raw);
        }

        var logFiles = Directory.GetFiles(paths.LogDirectory, "*.log");
        Assert.NotEmpty(logFiles);
        var content = File.ReadAllText(logFiles[0]);
        Assert.DoesNotContain(fakeGoogleKey, content);
        Assert.DoesNotContain(fakeMetaToken, content);
        Assert.DoesNotContain("supersecret123", content);
        Assert.Contains("[REDACTED]", content);

        var factory = new SqliteConnectionFactory(paths.DatabasePath);
        var init = new SqliteDatabaseInitializer(factory, TimeProvider.System);
        await init.InitializeAsync();
        var repo = new SqliteAppRepository(factory, redactor);
        await repo.InsertActivityLogAsync(new ActivityLogEntry(
            "log-1", "TEST_REDACT", "corr1", "Warning", "Security", raw, "WARN", DateTimeOffset.UtcNow));

        var logs = await repo.GetRecentActivityLogsAsync(5);
        Assert.Single(logs);
        Assert.DoesNotContain(fakeGoogleKey, logs[0].Message);
        Assert.DoesNotContain(fakeMetaToken, logs[0].Message);
    }

    [Fact]
    public async Task PreservesT00AndT01SafeguardsInMigratedProvidersAndPublishingService()
    {
        var factory = new SqliteConnectionFactory(paths.DatabasePath);
        var init = new SqliteDatabaseInitializer(factory, TimeProvider.System);
        await init.InitializeAsync();
        var repo = new SqliteAppRepository(factory, new SensitiveDataRedactor());
        var creds = new DpapiCredentialStore(paths.CredentialDirectory);
        var aiStore = new DpapiAiStateStore(paths.AiStateDirectory);

        // Gemini rejected key does not leak key
        var fakeKey = "AIzaRevokedTestKey1234567890ABCDEFG";
        creds.WriteSecret(IntegrationStatusService.GeminiApiKeyName, fakeKey);
        using var gemini = new GeminiProvider(creds, aiStore, TimeProvider.System, new StubHandler(_ =>
            new HttpResponseMessage(HttpStatusCode.BadRequest)
            {
                Content = JsonContent.Create(new
                {
                    error = new { message = "invalid " + fakeKey, details = new[] { new { reason = "API_KEY_REVOKED" } } }
                })
            }));
        var aiEx = await Assert.ThrowsAsync<AiError>(() => gemini.ListModelsAsync(default));
        Assert.DoesNotContain(fakeKey, aiEx.ToString());

        // PublishingService deduplication + reconciliation lock persisted in SQLite across failures
        var fbToken = Convert.ToHexString(RandomNumberGenerator.GetBytes(20));
        creds.WriteGrant(SocialChannel.Facebook, new SocialGrant { Token = fbToken, ExpiresUtc = DateTimeOffset.UtcNow.AddMinutes(10) });
        var responses = new Queue<HttpResponseMessage>([
            new(HttpStatusCode.OK) { Content = JsonContent.Create(new { id = "456", name = "Test Page" }) },
            new(HttpStatusCode.OK) { Content = JsonContent.Create(new { id = "456", name = "Test Page" }) },
            new((HttpStatusCode)429) { Content = JsonContent.Create(new { error = new { code = 4 } }) },
            new(HttpStatusCode.OK) { Content = JsonContent.Create(new { id = "456", name = "Test Page" }) }
        ]);
        using var fb = new FacebookClient(creds, new StubHandler(_ => responses.Dequeue()));
        var pub = new PublishingService(repo, TimeProvider.System);
        var post = new SocialPost("Bài thử nghiệm đối soát");

        await Assert.ThrowsAsync<MetaException>(() => pub.SendLiveAsync(fb, post, null, null, (_, _, _) => true, default));
        var receipts = await repo.GetPublishingReceiptsAsync();
        Assert.Single(receipts);
        Assert.Equal(PublishingStatus.NeedsReconciliation, receipts[0].Status);

        // Second attempt with same content is blocked as duplicate / unresolved
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            pub.SendLiveAsync(fb, new SocialPost("  Bài thử nghiệm   đối soát "), null, null, (_, _, _) => true, default));
    }

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        if (tempDir.Exists)
            tempDir.Delete(recursive: true);
    }

    private sealed class StubHandler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) =>
            Task.FromResult(respond(request));
    }
}
