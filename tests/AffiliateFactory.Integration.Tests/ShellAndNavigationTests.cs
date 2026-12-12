using System.IO;
using AffiliateFactory.Application.Services;
using AffiliateFactory.Core.Enums;
using AffiliateFactory.Desktop;
using AffiliateFactory.Desktop.Navigation;
using AffiliateFactory.Desktop.ViewModels;
using AffiliateFactory.Infrastructure.Configuration;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace AffiliateFactory.Integration.Tests;

public sealed class ShellAndNavigationTests : IDisposable
{
    private readonly DirectoryInfo tempDir = Directory.CreateTempSubdirectory("jcool-t03-");
    private readonly StoragePaths paths;

    public ShellAndNavigationTests() => paths = StoragePaths.CreateForDirectory(tempDir.FullName);

    [Fact]
    public async Task NavigationSupportsAllTenDestinationsWithLazyInitialization()
    {
        using var host = App.BuildHost(paths);
        var bootstrap = host.Services.GetRequiredService<AppBootstrapService>();
        var snapshot = await bootstrap.InitializeAsync();
        var nav = host.Services.GetRequiredService<INavigationService>();
        var mainVm = host.Services.GetRequiredService<MainWindowViewModel>();

        Assert.Equal(10, nav.Destinations.Count);
        Assert.Equal(10, mainVm.NavigationItems.Count);
        Assert.False(nav.IsInitialized(NavigationSection.Settings));
        Assert.False(nav.IsInitialized(NavigationSection.ActivityLogs));

        await mainVm.InitializeAsync(snapshot);
        Assert.True(nav.IsInitialized(NavigationSection.Dashboard));
        Assert.False(nav.IsInitialized(NavigationSection.Settings));
        Assert.Equal("D01", mainVm.CurrentScreenCode);

        // Sidebar collapse & expand
        Assert.Equal(228, mainVm.SidebarWidth);
        mainVm.ToggleSidebarCommand.Execute(null);
        Assert.True(mainVm.IsSidebarCollapsed);
        Assert.Equal(64, mainVm.SidebarWidth);

        // Visit every destination D01..D10 and confirm ViewModel initializes cleanly
        foreach (var destination in nav.Destinations)
        {
            mainVm.NavigateTo(destination.Section);
            Assert.Equal(destination.Code, mainVm.CurrentScreenCode);
            Assert.Equal(destination.Title, mainVm.CurrentPageTitle);
            Assert.True(nav.IsInitialized(destination.Section));
            var page = Assert.IsAssignableFrom<PageViewModelBase>(mainVm.CurrentViewModel);
            await page.EnsureLoadedAsync();
            Assert.False(page.HasError);
        }
    }

    [Fact]
    public async Task DashboardAndScaffoldsPreserveTruthfulStatusesAndSafeDisabledStates()
    {
        using var host = App.BuildHost(paths);
        var bootstrap = host.Services.GetRequiredService<AppBootstrapService>();
        var snapshot = await bootstrap.InitializeAsync();
        var nav = host.Services.GetRequiredService<INavigationService>();
        var mainVm = host.Services.GetRequiredService<MainWindowViewModel>();
        await mainVm.InitializeAsync(snapshot);

        // D01 Dashboard: unavailable external metrics, safe disabled campaign controls, honest integration statuses
        var dashboard = Assert.IsType<DashboardViewModel>(mainVm.CurrentViewModel);
        Assert.Equal("Chưa khả dụng", dashboard.TodayCommissionText);
        Assert.Equal("Chưa khả dụng", dashboard.ClickCountText);
        Assert.Equal("0", dashboard.PublishedPostsText);
        Assert.Equal("0", dashboard.ActiveCampaignsText);
        Assert.False(dashboard.StartCampaignCommand.CanExecute(null));
        Assert.False(dashboard.PauseCampaignCommand.CanExecute(null));
        Assert.False(dashboard.ResumeCampaignCommand.CanExecute(null));
        Assert.False(dashboard.StopCampaignCommand.CanExecute(null));
        Assert.True(dashboard.RunWorkerCheckCommand.CanExecute(null));
        Assert.False(dashboard.StopWorkerCommand.CanExecute(null));
        Assert.Equal(5, dashboard.IntegrationStatuses.Count);
        Assert.Contains(dashboard.IntegrationStatuses, s => s.Component.Contains("Muasam.pro") && s.Status == IntegrationCapabilityStatus.ManualOnly);
        Assert.Contains(dashboard.IntegrationStatuses, s => s.Component.Contains("Threads") && s.Status == IntegrationCapabilityStatus.RequiresPermission);
        Assert.Contains(dashboard.IntegrationStatuses, s => s.Component.Contains("Facebook") && s.Status == IntegrationCapabilityStatus.RequiresPermission);

        // D02 Accounts: all 4 provider cards loaded, Test Gemini disabled until key saved
        nav.NavigateTo(NavigationSection.Accounts);
        var accounts = Assert.IsType<AccountsViewModel>(nav.CurrentViewModel);
        await accounts.EnsureLoadedAsync();
        Assert.Equal(4, accounts.ProviderCards.Count);
        Assert.False(accounts.TestGeminiConnectionCommand.CanExecute(null));
        Assert.False(accounts.RequestRemoveGeminiKeyCommand.CanExecute(null));

        // D05 Campaigns & D08 Revenue: disabled future actions
        nav.NavigateTo(NavigationSection.Campaigns);
        var campaigns = Assert.IsType<CampaignsViewModel>(nav.CurrentViewModel);
        Assert.False(campaigns.StartCampaignPlaceholderCommand.CanExecute(null));

        nav.NavigateTo(NavigationSection.Revenue);
        var revenue = Assert.IsType<RevenueViewModel>(nav.CurrentViewModel);
        Assert.False(revenue.SyncRevenuePlaceholderCommand.CanExecute(null));

        // D09 Activity Logs: displays real persisted sanitized logs and filters accurately
        nav.NavigateTo(NavigationSection.ActivityLogs);
        var logs = Assert.IsType<ActivityLogsViewModel>(nav.CurrentViewModel);
        await logs.EnsureLoadedAsync();
        Assert.False(logs.IsEmpty);
        logs.SelectedLevel = "Error";
        Assert.True(logs.IsEmpty);
        logs.SelectedLevel = "Information";
        Assert.False(logs.IsEmpty);

        // D10 Settings: delegates credential management to D02, working Dialog/Toast preview
        nav.NavigateTo(NavigationSection.Settings);
        var settings = Assert.IsType<SettingsViewModel>(nav.CurrentViewModel);
        await settings.EnsureLoadedAsync();
        Assert.True(settings.OpenAccountsManagerCommand.CanExecute(null));
        settings.PreviewToastCommand.Execute(null);
        Assert.True(mainVm.Feedback.HasActiveToast);
        mainVm.DismissToastCommand.Execute(null);
        Assert.False(mainVm.Feedback.HasActiveToast);
    }

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        if (tempDir.Exists)
            tempDir.Delete(recursive: true);
    }
}
