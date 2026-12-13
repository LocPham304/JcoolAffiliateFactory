using System.IO;
using System.Web;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using AffiliateFactory.Application.Services;
using AffiliateFactory.Core.Contracts;
using AffiliateFactory.Core.Enums;
using AffiliateFactory.Desktop.Mvvm;
using AffiliateFactory.Desktop.Navigation;
using AffiliateFactory.Desktop.ViewModels;
using AffiliateFactory.Infrastructure;
using AffiliateFactory.Infrastructure.Configuration;
using AffiliateFactory.Infrastructure.Providers;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace AffiliateFactory.Integration.Tests;

public sealed class FacebookPublisherTests : IDisposable
{
    private readonly DirectoryInfo root = Directory.CreateTempSubdirectory("jcool-pages-");
    private readonly FacebookFixture mock = new();
    private readonly ThreadsClock clock = new();
    private readonly ServiceProvider services;
    private static readonly FacebookInput Text = new("777", FacebookKind.Text, FacebookPublishingService.TestText);
    private StoragePaths Paths => StoragePaths.CreateForDirectory(root.FullName);
    private AccountManagerService Accounts => services.GetRequiredService<AccountManagerService>();
    private FacebookPublishingService Publisher => services.GetRequiredService<FacebookPublishingService>();
    private ICredentialStore Credentials => services.GetRequiredService<ICredentialStore>();
    private IAppRepository Repo => services.GetRequiredService<IAppRepository>();

    public FacebookPublisherTests() => services = Build();
    private ServiceProvider Build() => new ServiceCollection().AddAffiliateFactoryInfrastructure(Paths)
        .AddSingleton<TimeProvider>(clock)
        .AddSingleton(sp => new FacebookClient(sp.GetRequiredService<ICredentialStore>(), mock))
        .BuildServiceProvider();

    private async Task<DiscoveredFacebookPage> Login()
    {
        await services.GetRequiredService<AppBootstrapService>().InitializeAsync();
        var session = await Accounts.FacebookLoginAsync("123", "", "fixture", mock, url =>
        {
            var uri = new Uri(url);
            var query = HttpUtility.ParseQueryString(uri.Query);
            Assert.Equal("www.facebook.com", uri.Host);
            Assert.Equal("/v27.0/dialog/oauth", uri.AbsolutePath);
            Assert.Equal(FacebookPolicy.Scope, query["scope"]);
            Assert.Equal(FacebookPolicy.Redirect, query["redirect_uri"]);
            Assert.Equal(64, query["state"]?.Length);
            Assert.DoesNotContain("fixture", url);
        }, default);
        Assert.Equal("100", session.User.Id);
        var result = await Accounts.DiscoverFacebookPagesAsync(session.Token);
        Assert.Null(Credentials.ReadGrant(SocialChannel.Facebook));
        return Assert.Single(result.Pages);
    }

    private async Task Connect() => await Accounts.ConnectFacebookPageAsync(await Login(), 30);

    [Fact]
    public async Task InvalidStateAndInsufficientGrantsCannotConnect()
    {
        mock.BadState = true;
        Assert.Equal(MetaIssue.BadCallback, (await Assert.ThrowsAsync<MetaException>(Login)).Issue);
        mock.BadState = false;
        mock.Missing = true;
        var page = await Login();
        await Assert.ThrowsAsync<MetaException>(() => Accounts.ConnectFacebookPageAsync(page, 60));
        Assert.Null(Credentials.ReadGrant(SocialChannel.Facebook));
    }

    [Fact]
    public async Task OnlyIssuedPageIsAcceptedAndDpapiSurvivesRestart()
    {
        var page = await Login();
        Assert.Empty(page.AccessToken);
        await Assert.ThrowsAsync<MetaException>(() => Accounts.ConnectFacebookPageAsync(page with { Id = "555" }, 15));
        await Accounts.ConnectFacebookPageAsync(page, 15);
        using var restart = Build();
        var store = restart.GetRequiredService<ICredentialStore>();
        Assert.True(store.ReadGrant(SocialChannel.Facebook)?.Token == mock.Page);
        Assert.Null(store.ReadGrant(SocialChannel.Threads));
        var manager = restart.GetRequiredService<AccountManagerService>();
        Assert.Equal(ConnectionStatus.Connected, (await manager.VerifyFacebookConnectionAsync()).Status);
        await Assert.ThrowsAsync<MetaException>(() => Publisher.ApproveAsync(Text with { PageId = "555" }));
        clock.Offset = TimeSpan.FromHours(2);
        Assert.Equal(MetaIssue.Expired, (await Assert.ThrowsAsync<MetaException>(() => Publisher.ApproveAsync(Text))).Issue);
    }

    [Fact]
    public async Task TextIsSingleUseAndJournalIsProviderScoped()
    {
        await Connect();
        var changed = await Publisher.ApproveAsync(Text);
        await Assert.ThrowsAsync<InvalidDataException>(() => Publisher.PublishConfirmedAsync(changed, Text with { Text = "Đã đổi" }));
        var first = await Publisher.ApproveAsync(Text);
        var item = await Publisher.PublishConfirmedAsync(first, Text);
        Assert.Equal(PublishingStatus.Published, item.Status);
        Assert.Equal(Text.Text, mock.Message);
        Assert.Equal("777_888", item.PostId);
        Assert.NotNull(item.Permalink);
        await Assert.ThrowsAsync<InvalidDataException>(() => Publisher.PublishConfirmedAsync(first, Text));
        var second = await Publisher.ApproveAsync(Text);
        await Assert.ThrowsAsync<InvalidDataException>(() => Publisher.PublishConfirmedAsync(second, Text));
        Assert.Equal(1, mock.Sends);
        using var restart = Build();
        Assert.Equal(item.Digest, Assert.Single(await restart.GetRequiredService<IFacebookJournal>().ReadAsync(default)).Digest);
        Assert.Empty(await restart.GetRequiredService<IThreadsJournal>().ReadAsync(default));
    }

    [Fact]
    public async Task PhotoRequiresRightsAndUnchangedDecodedBytes()
    {
        await Connect();
        var file = Path.Combine(root.FullName, "demo.png");
        void Write(byte value)
        {
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(BitmapSource.Create(1, 1, 96, 96, PixelFormats.Gray8, null, new[] { value }, 1)));
            using var stream = File.Create(file);
            encoder.Save(stream);
        }
        var input = Text with { Kind = FacebookKind.Photo, File = file, Authorized = true };
        await Assert.ThrowsAsync<InvalidDataException>(() => Publisher.ApproveAsync(input));
        File.WriteAllText(file, "not an image");
        await Assert.ThrowsAsync<InvalidDataException>(() => Publisher.ApproveAsync(input));
        Write(45);
        await Assert.ThrowsAsync<InvalidDataException>(() => Publisher.ApproveAsync(input with { Authorized = false }));
        var stale = await Publisher.ApproveAsync(input);
        Write(60);
        await Assert.ThrowsAsync<InvalidDataException>(() => Publisher.PublishConfirmedAsync(stale, input));
        var ticket = await Publisher.ApproveAsync(input);
        var item = await Publisher.PublishConfirmedAsync(ticket, input);
        Assert.Equal(PublishingStatus.Published, item.Status);
        Assert.Equal("777_888", item.PostId);
        Assert.NotNull(item.PhotoHash);
        Assert.Equal(File.ReadAllBytes(file), mock.Photo);
        Assert.Equal(input.Text, mock.Message);
    }

    [Fact]
    public async Task LinkRetainsExactEncodingAndRechecksEligibility()
    {
        await Connect();
        var source = ThreadsFixture.Example();
        const string destination = "https://example.invalid/item?x=%2fA&ref=B+3";
        var link = source.Link! with { ConvertedUrl = destination };
        await Repo.UpsertProductAsync(source.Product!);
        await Repo.UpsertAffiliateLinkAsync(link);
        var input = Text with { Kind = FacebookKind.Link, LinkId = link.Id, Url = destination,
            Text = "Mẫu sản phẩm thử nghiệm.\n\n" + FacebookPublishingService.Disclosure };
        var ticket = await Publisher.ApproveAsync(input);
        await Repo.UpsertAffiliateLinkAsync(link with { ProviderName = "Muasam.pro" });
        await Assert.ThrowsAsync<InvalidDataException>(() => Publisher.PublishConfirmedAsync(ticket, input));
        await Assert.ThrowsAsync<InvalidDataException>(() => Publisher.ApproveAsync(Text with { Text = "https://muasam.pro/a" }));
        await Repo.UpsertAffiliateLinkAsync(link);
        var before = await Publisher.ApproveAsync(input);
        await Assert.ThrowsAsync<InvalidDataException>(() => Publisher.PublishConfirmedAsync(before, input with { Url = destination + "3" }));
        var item = await Publisher.PublishConfirmedAsync(await Publisher.ApproveAsync(input), input);
        Assert.Equal(destination, mock.Destination);
        Assert.Equal(destination, item.Destination);
        Assert.Equal(PublishingStatus.Published, item.Status);
    }

    [Theory]
    [InlineData(401, PublishingStatus.PermissionRequired)]
    [InlineData(403, PublishingStatus.PermissionRequired)]
    [InlineData(429, PublishingStatus.Blocked)]
    [InlineData(503, PublishingStatus.OutcomeUnknown)]
    public async Task FailureNeverRetries(int status, PublishingStatus expected)
    {
        await Connect();
        mock.Status = status;
        var item = await Publisher.PublishConfirmedAsync(await Publisher.ApproveAsync(Text), Text);
        Assert.Equal(expected, item.Status);
        Assert.DoesNotContain(mock.Page, item.Error!);
        if (status == 429)
            Assert.Equal(MetaIssue.RateLimited, (await Assert.ThrowsAsync<MetaException>(() => Publisher.ApproveAsync(Text))).Issue);
        Assert.Equal(1, mock.Sends);
    }

    [Fact]
    public async Task LostResponseBlocksPageUntilReadOnlyReconciliation()
    {
        await Connect();
        mock.LostResponse = true;
        var item = await Publisher.PublishConfirmedAsync(await Publisher.ApproveAsync(Text), Text);
        Assert.Equal(PublishingStatus.OutcomeUnknown, item.Status);
        var other = Text with { Text = "Bài khác" };
        var ticket = await Publisher.ApproveAsync(other);
        await Assert.ThrowsAsync<InvalidDataException>(() => Publisher.PublishConfirmedAsync(ticket, other));
        await Assert.ThrowsAsync<InvalidDataException>(() => Publisher.ReconcileAsync(item.Id));
        clock.Offset = TimeSpan.FromMinutes(2);
        Assert.Equal(PublishingStatus.Published, (await Publisher.ReconcileAsync(item.Id)).Status);
        Assert.Equal(1, mock.Sends);
    }

    [Fact]
    public async Task EditedDialogCannotPublishAndConcurrentReservationsAreExclusive()
    {
        await Connect();
        var feedback = new ShellFeedbackHub();
        var vm = new FacebookPublisherViewModel(Publisher, Accounts, services.GetRequiredService<IFacebookPhotoReader>(),
            feedback, new NavigationService(NavigationService.AllDestinations.ToDictionary(d => d.Section,
                _ => new Func<ObservableObject>(() => throw new InvalidOperationException()))));
        await vm.LoadAsync();
        vm.Approve.Execute(null);
        for (var i = 0; i < 200 && !vm.Idle; i++) await Task.Delay(10);
        Assert.True(vm.Publish.CanExecute(null));
        vm.Publish.Execute(null);
        var dialog = feedback.ActiveDialog!;
        Assert.Contains(Text.Text, dialog.Message);
        vm.Body += " Nội dung mới.";
        await dialog.OnConfirmAsync!();
        Assert.Equal(0, mock.Sends);
        var journal = services.GetRequiredService<IFacebookJournal>();
        var now = DateTimeOffset.UtcNow;
        async Task<bool> Reserve(string key)
        {
            try
            {
                await journal.ReserveAsync(new PublishingOperation(key, "777", null, key,
                    PublishingStatus.Publishing, now, now), key, default);
                return true;
            }
            catch (InvalidDataException) { return false; }
        }
        var results = await Task.WhenAll(Task.Run(() => Reserve("first")), Task.Run(() => Reserve("second")));
        Assert.Single(results, ok => ok);
    }

    public void Dispose()
    {
        services.Dispose();
        SqliteConnection.ClearAllPools();
        root.Delete(true);
    }
}
