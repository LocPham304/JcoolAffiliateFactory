using System.IO;
using System.Text;
using AffiliateFactory.Application.Services;
using AffiliateFactory.Core.Contracts;
using AffiliateFactory.Core.Enums;
using AffiliateFactory.Core.Validation;
using AffiliateFactory.Infrastructure;
using AffiliateFactory.Infrastructure.Configuration;
using AffiliateFactory.Infrastructure.Providers;
using AffiliateFactory.Desktop.Mvvm;
using AffiliateFactory.Desktop.Navigation;
using AffiliateFactory.Desktop.ViewModels;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace AffiliateFactory.Integration.Tests;

public sealed class ThreadsPublishingTests : IDisposable
{
    private readonly DirectoryInfo directory = Directory.CreateTempSubdirectory("jcool-threads-");
    private readonly ThreadsClock clock = new();
    private readonly ThreadsFixture http = new();
    private readonly ServiceProvider services;
    private StoragePaths Paths => StoragePaths.CreateForDirectory(directory.FullName);
    private AccountManagerService Accounts => services.GetRequiredService<AccountManagerService>();
    private ThreadsPublishingService Publisher => services.GetRequiredService<ThreadsPublishingService>();
    private static ThreadsPreview Neutral => ThreadsText.Review(null, null, null, ThreadsText.TestText);

    public ThreadsPublishingTests() => services = CreateServices();

    private ServiceProvider CreateServices() => new ServiceCollection().AddAffiliateFactoryInfrastructure(Paths)
        .AddSingleton<TimeProvider>(clock)
        .AddSingleton(sp => new ThreadsClient(sp.GetRequiredService<ICredentialStore>(), http, clock))
        .BuildServiceProvider();

    private async Task Login()
    {
        await services.GetRequiredService<AppBootstrapService>().InitializeAsync();
        Assert.Equal(0, http.Requests);
        var auth = await Accounts.BeginThreadsOAuthAsync("123456", "https://example.invalid/cb");
        await Accounts.CompleteThreadsOAuthAsync(auth, $"{auth.RedirectUri}?state={auth.State}&code=fixture", "fixture");
        Assert.Null(Accounts.ThreadsQuota);
    }

    private async Task<PublishingOperation> Publish(CancellationToken ct = default) =>
        await Publisher.PublishConfirmedAsync(await Publisher.ApproveAsync("777", Neutral, ct), (_, _) => { }, ct);

    [Fact]
    public async Task CallbackBoundToPendingStateAndConsumedEvenOnFailure()
    {
        var client = services.GetRequiredService<ThreadsClient>();
        var auth = client.CreateAuthorizationSession("123", new("https://example.invalid/cb"));
        Assert.DoesNotContain("code_challenge", auth.AuthorizationUrl);
        foreach (var state in new[] { "wrong", auth.State })
            Assert.Equal(MetaIssue.BadCallback, (await Assert.ThrowsAsync<MetaException>(() =>
                client.CompleteAuthorizationAsync(auth, $"{auth.RedirectUri}?state={state}&code=fixture","fixture",default))).Issue);
        Assert.Equal(0, http.Requests);
        Assert.Throws<MetaException>(() => new ThreadsLogin("123", new("https://localhost/cb")));
        var redactor = services.GetRequiredService<ISensitiveDataRedactor>();
        Assert.DoesNotContain(http.Marker, redactor.Redact($"?code={http.Marker}&state={http.Marker} \"access_token\":\"{http.Marker}\""));
    }

    [Fact]
    public async Task EncryptedGrantAndVerifiedReceiptSurviveRestartAndBlockDuplicate()
    {
        await Login();
        var stored = Directory.GetFiles(Paths.CredentialDirectory,"*.dpapi").Single();
        Assert.DoesNotContain(http.Marker, Encoding.UTF8.GetString(File.ReadAllBytes(stored)));
        var result = await Publish();
        Assert.Equal(PublishingStatus.Published, result.Status);
        Assert.Equal("999", result.PostId);
        Assert.NotNull(result.Permalink);
        Assert.NotNull(result.PublishedUtc);
        Assert.Equal(ThreadsText.TestText, http.Text);
        Assert.Null(http.AiLabel);
        using var restart = CreateServices();
        await restart.GetRequiredService<AppBootstrapService>().InitializeAsync();
        var after = restart.GetRequiredService<ThreadsPublishingService>();
        Assert.Equal(result, Assert.Single(await after.HistoryAsync()));
        var approval = await after.ApproveAsync("777", Neutral, default);
        await Assert.ThrowsAsync<InvalidDataException>(() => after.PublishConfirmedAsync(approval, (_,_) => {}, default));
        Assert.Equal(1, http.Posts);
    }

    [Fact]
    public async Task LongGrantRequiresSameIdentityAndRefreshCooldown()
    {
        await Login();
        await Assert.ThrowsAsync<MetaException>(() => Accounts.RefreshThreadsAsync(null, default));
        http.User = "123";
        await Assert.ThrowsAsync<MetaException>(() => Accounts.RefreshThreadsAsync("fixture", default));
        http.User = "777";
        await Accounts.RefreshThreadsAsync("fixture", default);
        Assert.NotNull(services.GetRequiredService<ICredentialStore>().ReadGrant(SocialChannel.Threads)?.LongLivedSinceUtc);
        await Assert.ThrowsAsync<MetaException>(() => Accounts.RefreshThreadsAsync(null, default));
        clock.Offset = TimeSpan.FromDays(2);
        await Accounts.RefreshThreadsAsync(null, default);
        Assert.True((await Accounts.DisconnectThreadsAsync()).LocalCleared);
        await Assert.ThrowsAsync<MetaException>(() => Publisher.ApproveAsync("777", Neutral, default));
    }

    [Theory]
    [InlineData(401, MetaIssue.Expired)]
    [InlineData(403, MetaIssue.Denied)]
    [InlineData(429, MetaIssue.RateLimited)]
    public async Task PermissionProbeDoesNotInventPermission(int status, MetaIssue expected)
    {
        await Login();
        http.QuotaStatus = status;
        Assert.Equal(expected, (await Assert.ThrowsAsync<MetaException>(() => Publisher.ApproveAsync("777", Neutral, default))).Issue);
        Assert.Null(Accounts.ThreadsQuota);
        Assert.Equal(0, http.Posts);
        if (status == 401)
            Assert.Equal(ConnectionStatus.Expired, (await Accounts.GetAllAccountsAsync()).Single(a => a.Platform == PlatformType.Threads).Status);
    }

    [Theory]
    [InlineData(400, PublishingStatus.Blocked)]
    [InlineData(401, PublishingStatus.PermissionRequired)]
    [InlineData(403, PublishingStatus.PermissionRequired)]
    [InlineData(429, PublishingStatus.Blocked)]
    [InlineData(503, PublishingStatus.OutcomeUnknown)]
    public async Task FailureIsSanitizedAndNeverRetried(int status, PublishingStatus expected)
    {
        await Login();
        http.PublishStatus = status;
        Assert.Equal(expected, (await Publish()).Status);
        Assert.DoesNotContain(http.Marker, Assert.Single(await Publisher.HistoryAsync()).Error!);
        Assert.Equal(1, http.Posts);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task UnknownRequiresReadOnlyReconciliation(bool knownId)
    {
        await Login();
        http.VerifyFails = knownId;
        http.PublishStatus = knownId ? 200 : 0;
        var item = await Publish();
        Assert.Equal(PublishingStatus.OutcomeUnknown, item.Status);
        Assert.Equal(knownId, item.PostId != null);
        await Assert.ThrowsAsync<InvalidDataException>(() => Publish());
        await Assert.ThrowsAsync<InvalidOperationException>(() => Publisher.ReconcileAsync(item.Id, default));
        clock.Offset = TimeSpan.FromMinutes(2);
        http.VerifyFails = false;
        Assert.Equal(PublishingStatus.Published, (await Publisher.ReconcileAsync(item.Id, default)).Status);
        Assert.Equal(1, http.Posts);
    }

    [Fact]
    public async Task CancelBeforeSubmissionAndPreventConcurrentOrReplayedApproval()
    {
        await Login();
        var first = await Publisher.ApproveAsync("777", Neutral, default);
        var second = await Publisher.ApproveAsync("777", Neutral, default);
        using var cancel = new CancellationTokenSource();
        Task? concurrent = null;
        http.OnCreate = () =>
        {
            concurrent = Publisher.PublishConfirmedAsync(second, (_,_) => {}, default);
            cancel.Cancel();
        };
        var item = await Publisher.PublishConfirmedAsync(first, (_,_) => {}, cancel.Token);
        Assert.Equal(PublishingStatus.Failed, item.Status);
        await Assert.ThrowsAsync<InvalidOperationException>(() => concurrent!);
        await Assert.ThrowsAsync<InvalidOperationException>(() => Publisher.PublishConfirmedAsync(first, (_,_) => {}, default));
        Assert.Equal(0, http.Posts);
    }

    [Fact]
    public async Task RecheckHashEligibilityAndExactPayloadForDryDraft()
    {
        await Login();
        var s = ThreadsFixture.Example();
        var repo = services.GetRequiredService<IAppRepository>();
        await repo.UpsertProductAsync(s.Product!);
        await repo.UpsertAffiliateLinkAsync(s.Link!);
        await repo.UpsertContentDraftAsync(s.Draft!);
        var preview = s.Review(s.Body + " Bạn chọn màu nào?");
        Assert.Empty(preview.Errors);
        Assert.Empty(await Publisher.HistoryAsync());
        await Assert.ThrowsAsync<InvalidDataException>(() => Publisher.ApproveAsync("777", preview with { FinalText = "changed" }, default));
        var approval = await Publisher.ApproveAsync("777", preview, default);
        await repo.UpsertAffiliateLinkAsync(s.Link! with { EligibilityStatus = EligibilityStatus.Blocked });
        await Assert.ThrowsAsync<InvalidDataException>(() => Publisher.PublishConfirmedAsync(approval, (_,_) => {}, default));
        Assert.Equal(0, http.Posts);
        await repo.UpsertAffiliateLinkAsync(s.Link!);
        var item = await Publisher.PublishConfirmedAsync(await Publisher.ApproveAsync("777", preview, default), (_,_) => {}, default);
        Assert.Equal(PublishingStatus.Published, item.Status);
        Assert.Equal(preview.FinalText, http.Text);
        Assert.EndsWith(s.Link!.ConvertedUrl!, http.Text!);
        Assert.Equal("true", http.AiLabel);
        Assert.Equal(ReviewStatus.ApprovedDryOnly, (await repo.GetContentDraftByIdAsync(s.Draft!.Id))!.ReviewStatus);
    }

    [Fact]
    public void AdversarialContentAndAffiliateChangesAreBlocked()
    {
        var s = ThreadsFixture.Example();
        var d = s.Draft!;
        var link = s.Link!;
        foreach (var variant in new[]
        {
            s with { Link = link with { ProviderName = "Muasam.pro" } },
            s with { Link = link with { VerificationStatus = AffiliateVerificationStatus.Unverified } },
            s with { Link = link with { ConvertedUrl = link.ConvertedUrl + "1" } },
            s with { Draft = d with { MediaKey = "image" } },
            s with { Draft = d with { BodyText = "tamper" } },
            s with { Draft = d with { IsArchived = true } },
            s with { Draft = d with { DisclosureText = "" } }
        }) Assert.NotEmpty(variant.Review(s.Body).Errors);
        Assert.NotEmpty(s.Review(new string('a', 501)).Errors);
        Assert.NotEmpty(s.Review("https://example.invalid").Errors);
        Assert.NotEmpty(ThreadsText.Review(null, null, null, "Đổi bài thử").Errors);
        Assert.False(ThreadsText.SafePermalink(new("https://threads.com.fake.invalid/post/id")));
    }

    [Fact]
    public async Task EditingWhileDialogIsOpenInvalidatesConfirmation()
    {
        await Login();
        var s = ThreadsFixture.Example();
        var repo = services.GetRequiredService<IAppRepository>();
        await repo.UpsertProductAsync(s.Product!);
        await repo.UpsertAffiliateLinkAsync(s.Link!);
        await repo.UpsertContentDraftAsync(s.Draft!);
        var feedback = new ShellFeedbackHub();
        var vm = new ThreadsPublisherViewModel(Publisher, Accounts, feedback,
            new NavigationService(NavigationService.AllDestinations.ToDictionary(d => d.Section,
                _ => new Func<ObservableObject>(() => throw new InvalidOperationException()))));
        await vm.LoadAsync(s.Draft!.Id);
        Assert.False(vm.Publish.CanExecute(null));
        vm.Approve.Execute(null);
        for (var i = 0; i < 200 && !vm.Idle; i++) await Task.Delay(10);
        Assert.True(vm.Publish.CanExecute(null));
        vm.Publish.Execute(null);
        var dialog = feedback.ActiveDialog!;
        Assert.Contains(vm.Preview.FinalText, dialog.Message);
        vm.Body += " Thêm một câu.";
        Assert.False(vm.Publish.CanExecute(null));
        await dialog.OnConfirmAsync!();
        Assert.Equal(0, http.Posts);
        Assert.Empty(await Publisher.HistoryAsync());
    }

    [Fact]
    public async Task Migration006PreservesLegacyReceiptAndSkipsItInLiveHistory()
    {
        await using var db = new SqliteConnection($"Data Source={Paths.DatabasePath}");
        await db.OpenAsync();
        await using var command = db.CreateCommand();
        command.CommandText = """
            CREATE TABLE SchemaMigrations (Version TEXT PRIMARY KEY, Name TEXT, AppliedUtc TEXT);
            INSERT INTO SchemaMigrations (Version) VALUES ('001'),('002'),('003'),('004'),('005');
            CREATE TABLE PublishingReceipts (Id TEXT PRIMARY KEY, DeduplicationKey TEXT UNIQUE, Channel TEXT, TargetId TEXT,
                ContentDraftId TEXT, ReplyDraftId TEXT, Status TEXT, RemotePostId TEXT, IsDryRun INTEGER, AttemptedUtc TEXT, UpdatedUtc TEXT);
            INSERT INTO PublishingReceipts (Id, DeduplicationKey, Channel, Status, IsDryRun)
                VALUES ('old','dedup','Threads','DryRunLogged',1);
            """;
        await command.ExecuteNonQueryAsync();
        await services.GetRequiredService<IDatabaseInitializer>().InitializeAsync();
        command.CommandText = "SELECT Status FROM PublishingReceipts WHERE Id='old' AND FinalHash IS NULL";
        Assert.Equal("DryRunLogged", await command.ExecuteScalarAsync());
        Assert.Empty(await Publisher.HistoryAsync());
    }

    public void Dispose()
    {
        services.Dispose();
        SqliteConnection.ClearAllPools();
        directory.Delete(true);
    }
}
