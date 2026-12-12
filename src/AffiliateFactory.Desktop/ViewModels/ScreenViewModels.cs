using System.Collections.ObjectModel;
using AffiliateFactory.Application.Services;
using AffiliateFactory.Core.Contracts;
using AffiliateFactory.Core.Entities;
using AffiliateFactory.Desktop.Mvvm;
using AffiliateFactory.Desktop.Navigation;

namespace AffiliateFactory.Desktop.ViewModels;

public sealed class ProductsViewModel : PageViewModelBase
{
    private readonly IAppRepository repository;
    private readonly List<Product> allProducts = [];
    private string searchQuery = "";
    private string selectedMarketplace = "Tất cả sàn";

    public ProductsViewModel(IAppRepository repository)
        : base(NavigationService.AllDestinations.First(d => d.Section == NavigationSection.Products))
    {
        this.repository = repository;
        Products = [];
        Marketplaces = ["Tất cả sàn", "Shopee", "TikTokShop", "Lazada"];
        AddProductPlaceholderCommand = new RelayCommand(() => { }, () => false);
    }

    public ObservableCollection<Product> Products { get; }
    public IReadOnlyList<string> Marketplaces { get; }
    public RelayCommand AddProductPlaceholderCommand { get; }

    public string SearchQuery
    {
        get => searchQuery;
        set { if (SetProperty(ref searchQuery, value)) ApplyFilter(); }
    }

    public string SelectedMarketplace
    {
        get => selectedMarketplace;
        set { if (SetProperty(ref selectedMarketplace, value)) ApplyFilter(); }
    }

    public bool IsEmpty => Products.Count == 0;

    protected override async Task LoadCoreAsync(CancellationToken ct)
    {
        allProducts.Clear();
        allProducts.AddRange(await repository.GetProductsAsync(ct));
        ApplyFilter();
    }

    private void ApplyFilter()
    {
        Products.Clear();
        foreach (var p in allProducts)
        {
            if (SelectedMarketplace != "Tất cả sàn" && !string.Equals(p.Marketplace, SelectedMarketplace, StringComparison.OrdinalIgnoreCase))
                continue;
            if (!string.IsNullOrWhiteSpace(SearchQuery) &&
                !(p.Title?.Contains(SearchQuery, StringComparison.OrdinalIgnoreCase) == true ||
                  p.SourceUrl.Contains(SearchQuery, StringComparison.OrdinalIgnoreCase) ||
                  p.ProductKey.Contains(SearchQuery, StringComparison.OrdinalIgnoreCase)))
                continue;
            Products.Add(p);
        }
        OnPropertyChanged(nameof(IsEmpty));
    }
}

public sealed class AffiliateLinksViewModel : PageViewModelBase
{
    private readonly IAppRepository repository;
    private string urlInput = "";
    private string selectedProvider = "Muasam.pro (Nhập tay)";

    public AffiliateLinksViewModel(IAppRepository repository)
        : base(NavigationService.AllDestinations.First(d => d.Section == NavigationSection.AffiliateLinks))
    {
        this.repository = repository;
        Links = [];
        Providers = ["Muasam.pro (Nhập tay)", "Liên kết thủ công khác"];
        SaveManualLinkPlaceholderCommand = new RelayCommand(() => { }, () => false);
    }

    public ObservableCollection<AffiliateLink> Links { get; }
    public IReadOnlyList<string> Providers { get; }
    public RelayCommand SaveManualLinkPlaceholderCommand { get; }

    public string UrlInput { get => urlInput; set => SetProperty(ref urlInput, value); }
    public string SelectedProvider { get => selectedProvider; set => SetProperty(ref selectedProvider, value); }
    public bool IsEmpty => Links.Count == 0;

    protected override async Task LoadCoreAsync(CancellationToken ct)
    {
        Links.Clear();
        var products = await repository.GetProductsAsync(ct);
        foreach (var product in products)
        {
            var productLinks = await repository.GetAffiliateLinksByProductAsync(product.Id, ct);
            foreach (var link in productLinks)
                Links.Add(link);
        }
        OnPropertyChanged(nameof(IsEmpty));
    }
}

public sealed class CampaignsViewModel : PageViewModelBase
{
    public CampaignsViewModel()
        : base(NavigationService.AllDestinations.First(d => d.Section == NavigationSection.Campaigns))
    {
        CreateCampaignPlaceholderCommand = new RelayCommand(() => { }, () => false);
        StartCampaignPlaceholderCommand = new RelayCommand(() => { }, () => false);
        PauseCampaignPlaceholderCommand = new RelayCommand(() => { }, () => false);
        StopCampaignPlaceholderCommand = new RelayCommand(() => { }, () => false);
    }

    public RelayCommand CreateCampaignPlaceholderCommand { get; }
    public RelayCommand StartCampaignPlaceholderCommand { get; }
    public RelayCommand PauseCampaignPlaceholderCommand { get; }
    public RelayCommand StopCampaignPlaceholderCommand { get; }

    protected override Task LoadCoreAsync(CancellationToken ct) => Task.CompletedTask;
}

public sealed class ContentViewModel : PageViewModelBase
{
    private readonly IAppRepository repository;
    private ContentDraft? selectedDraft;

    public ContentViewModel(IAppRepository repository)
        : base(NavigationService.AllDestinations.First(d => d.Section == NavigationSection.Content))
    {
        this.repository = repository;
        Drafts = [];
        GenerateDraftPlaceholderCommand = new RelayCommand(() => { }, () => false);
        ApproveDraftPlaceholderCommand = new RelayCommand(() => { }, () => false);
        RejectDraftPlaceholderCommand = new RelayCommand(() => { }, () => false);
    }

    public ObservableCollection<ContentDraft> Drafts { get; }
    public RelayCommand GenerateDraftPlaceholderCommand { get; }
    public RelayCommand ApproveDraftPlaceholderCommand { get; }
    public RelayCommand RejectDraftPlaceholderCommand { get; }

    public ContentDraft? SelectedDraft
    {
        get => selectedDraft;
        set
        {
            if (SetProperty(ref selectedDraft, value))
                OnPropertyChanged(nameof(HasSelectedDraft));
        }
    }

    public bool IsEmpty => Drafts.Count == 0;
    public bool HasSelectedDraft => SelectedDraft != null;

    protected override async Task LoadCoreAsync(CancellationToken ct)
    {
        Drafts.Clear();
        foreach (var draft in await repository.GetContentDraftsAsync(ct))
            Drafts.Add(draft);
        SelectedDraft = Drafts.FirstOrDefault();
        OnPropertyChanged(nameof(IsEmpty));
    }
}

public sealed class OpportunitiesViewModel : PageViewModelBase
{
    private readonly IAppRepository repository;
    private Opportunity? selectedOpportunity;

    public OpportunitiesViewModel(IAppRepository repository)
        : base(NavigationService.AllDestinations.First(d => d.Section == NavigationSection.Opportunities))
    {
        this.repository = repository;
        Opportunities = [];
        SelectedReplyDrafts = [];
        ScanOpportunityPlaceholderCommand = new RelayCommand(() => { }, () => false);
        ApproveReplyPlaceholderCommand = new RelayCommand(() => { }, () => false);
    }

    public ObservableCollection<Opportunity> Opportunities { get; }
    public ObservableCollection<ReplyDraft> SelectedReplyDrafts { get; }
    public RelayCommand ScanOpportunityPlaceholderCommand { get; }
    public RelayCommand ApproveReplyPlaceholderCommand { get; }

    public Opportunity? SelectedOpportunity
    {
        get => selectedOpportunity;
        set
        {
            if (SetProperty(ref selectedOpportunity, value))
            {
                OnPropertyChanged(nameof(HasSelectedOpportunity));
                _ = LoadRepliesForSelectedAsync();
            }
        }
    }

    public bool IsEmpty => Opportunities.Count == 0;
    public bool HasSelectedOpportunity => SelectedOpportunity != null;

    protected override async Task LoadCoreAsync(CancellationToken ct)
    {
        Opportunities.Clear();
        foreach (var opp in await repository.GetOpportunitiesAsync(ct))
            Opportunities.Add(opp);
        SelectedOpportunity = Opportunities.FirstOrDefault();
        OnPropertyChanged(nameof(IsEmpty));
    }

    private async Task LoadRepliesForSelectedAsync()
    {
        SelectedReplyDrafts.Clear();
        if (SelectedOpportunity == null) return;
        foreach (var reply in await repository.GetReplyDraftsByOpportunityAsync(SelectedOpportunity.Id))
            SelectedReplyDrafts.Add(reply);
    }
}

public sealed class RevenueViewModel : PageViewModelBase
{
    public RevenueViewModel()
        : base(NavigationService.AllDestinations.First(d => d.Section == NavigationSection.Revenue))
    {
        SyncRevenuePlaceholderCommand = new RelayCommand(() => { }, () => false);
    }

    public RelayCommand SyncRevenuePlaceholderCommand { get; }

    protected override Task LoadCoreAsync(CancellationToken ct) => Task.CompletedTask;
}

public sealed class ActivityLogsViewModel : PageViewModelBase
{
    private readonly IAppRepository repository;
    private readonly List<ActivityLogEntry> allLogs = [];
    private string selectedLevel = "Tất cả mức";
    private string selectedDateFilter = "Tất cả thời gian";
    private string searchQuery = "";

    public ActivityLogsViewModel(IAppRepository repository)
        : base(NavigationService.AllDestinations.First(d => d.Section == NavigationSection.ActivityLogs))
    {
        this.repository = repository;
        FilteredLogs = [];
        Levels = ["Tất cả mức", "Information", "Warning", "Error"];
        DateFilters = ["Tất cả thời gian", "Hôm nay (UTC)"];
        ReloadLogsCommand = new AsyncRelayCommand(() => RefreshAsync());
    }

    public ObservableCollection<ActivityLogEntry> FilteredLogs { get; }
    public IReadOnlyList<string> Levels { get; }
    public IReadOnlyList<string> DateFilters { get; }
    public AsyncRelayCommand ReloadLogsCommand { get; }

    public string SelectedLevel
    {
        get => selectedLevel;
        set { if (SetProperty(ref selectedLevel, value)) ApplyFilter(); }
    }

    public string SelectedDateFilter
    {
        get => selectedDateFilter;
        set { if (SetProperty(ref selectedDateFilter, value)) ApplyFilter(); }
    }

    public string SearchQuery
    {
        get => searchQuery;
        set { if (SetProperty(ref searchQuery, value)) ApplyFilter(); }
    }

    public bool IsEmpty => FilteredLogs.Count == 0;
    public string CountLabel => $"{FilteredLogs.Count} / {allLogs.Count} bản ghi nhật ký cục bộ (đã lọc dữ liệu nhạy cảm)";

    protected override async Task LoadCoreAsync(CancellationToken ct)
    {
        allLogs.Clear();
        allLogs.AddRange(await repository.GetRecentActivityLogsAsync(100, ct));
        ApplyFilter();
    }

    private void ApplyFilter()
    {
        var todayUtc = DateTimeOffset.UtcNow.Date;
        FilteredLogs.Clear();
        foreach (var entry in allLogs)
        {
            if (SelectedLevel != "Tất cả mức" && !string.Equals(entry.Level, SelectedLevel, StringComparison.OrdinalIgnoreCase))
                continue;
            if (SelectedDateFilter == "Hôm nay (UTC)" && entry.CreatedUtc.UtcDateTime.Date != todayUtc)
                continue;
            if (!string.IsNullOrWhiteSpace(SearchQuery) &&
                !(entry.Message.Contains(SearchQuery, StringComparison.OrdinalIgnoreCase) ||
                  entry.EventId.Contains(SearchQuery, StringComparison.OrdinalIgnoreCase) ||
                  entry.Category.Contains(SearchQuery, StringComparison.OrdinalIgnoreCase)))
                continue;
            FilteredLogs.Add(entry);
        }
        OnPropertyChanged(nameof(IsEmpty));
        OnPropertyChanged(nameof(CountLabel));
    }
}

public sealed class SettingsViewModel : PageViewModelBase
{
    private readonly AppBootstrapService bootstrapService;
    private readonly AccountManagerService accountManager;
    private readonly INavigationService navigationService;
    private readonly IShellFeedbackService feedback;

    private string aiProviderName = "Google Gemini (IAIProvider)";
    private string preferredModel = "gemini-3.5-flash-lite";
    private string quotaSummary = "20 lượt tạo / 50.000 token mỗi ngày Pacific · Không bật billing";
    private string keyStatus = "Chưa có khóa cục bộ trong kho sản phẩm";
    private string geminiStatusLabel = "CHƯA CẤU HÌNH";
    private string geminiLastVerified = "Chưa xác minh kết nối trực tuyến";
    private string geminiUsageSummary = "Ngày PT: 0 HTTP · 0 lượt tạo · 0 token";
    private string storageSummary =
        @"SQLite: %LOCALAPPDATA%\JcoolAffiliateFactory\App\jcool.db
DPAPI: %LOCALAPPDATA%\JcoolAffiliateFactory\App\credentials\credentials.dpapi
Logs: %LOCALAPPDATA%\JcoolAffiliateFactory\App\logs\app-.log";
    private string migrationsSummary = "001_InitialSchema";
    private string tableCountsSummary = "Đang tải...";
    private bool noStartupNetworkCalls = true;
    private bool manualReviewRequired = true;
    private bool logRedactionEnabled = true;

    public SettingsViewModel(
        AppBootstrapService bootstrapService,
        AccountManagerService accountManager,
        INavigationService navigationService,
        IShellFeedbackService feedback)
        : base(NavigationService.AllDestinations.First(d => d.Section == NavigationSection.Settings))
    {
        this.bootstrapService = bootstrapService;
        this.accountManager = accountManager;
        this.navigationService = navigationService;
        this.feedback = feedback;

        OpenAccountsManagerCommand = new RelayCommand(() =>
        {
            this.navigationService.NavigateTo(NavigationSection.Accounts);
            if (this.navigationService.CurrentViewModel is AccountsViewModel accountsVm)
                accountsVm.SelectedPlatform = Core.Enums.PlatformType.Gemini;
        });
        PreviewDialogCommand = new RelayCommand(() =>
            this.feedback.ShowDialog(
                "Hộp thoại hệ thống (Design System)",
                "Các thao tác quản lý tài khoản và khóa bí mật được tập trung tại màn hình D02 Tài khoản để tránh trùng lặp cấu hình.",
                "Đóng"));
        PreviewToastCommand = new RelayCommand(() =>
            this.feedback.ShowToast(
                "Thông báo hệ thống",
                "Mẫu Toast Notification đang hoạt động bình thường.",
                "Info"));

        this.accountManager.AccountsChanged += (_, _) => _ = RefreshAsync();
    }

    public RelayCommand OpenAccountsManagerCommand { get; }
    public RelayCommand PreviewDialogCommand { get; }
    public RelayCommand PreviewToastCommand { get; }

    public string AiProviderName { get => aiProviderName; private set => SetProperty(ref aiProviderName, value); }
    public string PreferredModel { get => preferredModel; private set => SetProperty(ref preferredModel, value); }
    public string QuotaSummary { get => quotaSummary; private set => SetProperty(ref quotaSummary, value); }
    public string KeyStatus { get => keyStatus; private set => SetProperty(ref keyStatus, value); }
    public string GeminiStatusLabel { get => geminiStatusLabel; private set => SetProperty(ref geminiStatusLabel, value); }
    public string GeminiLastVerified { get => geminiLastVerified; private set => SetProperty(ref geminiLastVerified, value); }
    public string GeminiUsageSummary { get => geminiUsageSummary; private set => SetProperty(ref geminiUsageSummary, value); }
    public string StorageSummary { get => storageSummary; private set => SetProperty(ref storageSummary, value); }
    public string MigrationsSummary { get => migrationsSummary; private set => SetProperty(ref migrationsSummary, value); }
    public string TableCountsSummary { get => tableCountsSummary; private set => SetProperty(ref tableCountsSummary, value); }
    public bool NoStartupNetworkCalls { get => noStartupNetworkCalls; set => SetProperty(ref noStartupNetworkCalls, value); }
    public bool ManualReviewRequired { get => manualReviewRequired; set => SetProperty(ref manualReviewRequired, value); }
    public bool LogRedactionEnabled { get => logRedactionEnabled; set => SetProperty(ref logRedactionEnabled, value); }

    protected override async Task LoadCoreAsync(CancellationToken ct)
    {
        var snapshot = await bootstrapService.ReadSnapshotAsync(ct);
        var gemini = await accountManager.GetGeminiSnapshotAsync(ct);

        PreferredModel = gemini.SelectedModel;
        QuotaSummary = $"{gemini.DailyCallLimit} lượt tạo / {gemini.DailyTokenLimit:N0} token mỗi ngày Pacific · Không bật billing";
        GeminiStatusLabel = ProviderCardViewModel.FormatStatus(gemini.Status);
        KeyStatus = gemini.HasApiKey
            ? "Đã lưu khóa mã hóa DPAPI CurrentUser cục bộ (không hiển thị dạng rõ)"
            : "Chưa nhập khóa sản phẩm mới (không tự di chuyển khóa T00 cũ)";
        GeminiLastVerified = gemini.LastVerifiedUtc is { } dt
            ? $"{dt:yyyy-MM-dd HH:mm:ss} UTC"
            : "Chưa xác minh trực tuyến";
        GeminiUsageSummary =
            $"Ngày PT ({gemini.TodayUsage.Date}): HTTP {gemini.TodayUsage.Requests} · Tạo {gemini.TodayUsage.Generations}/{gemini.DailyCallLimit} · Token {gemini.TodayUsage.Total:N0}/{gemini.DailyTokenLimit:N0} · Cache hit {gemini.TodayUsage.Hits}";

        MigrationsSummary = string.Join(", ", snapshot.AppliedMigrations);
        var s = snapshot.Summary;
        TableCountsSummary =
            $"Accounts: {s.Accounts} · Products: {s.Products} · AffiliateLinks: {s.AffiliateLinks} · ContentDrafts: {s.ContentDrafts} · Opportunities: {s.Opportunities} · ReplyDrafts: {s.ReplyDrafts} · PublishingReceipts: {s.PublishingReceipts} · AIUsages: {s.AiUsageRecords} · ActivityLogs: {s.ActivityLogs} · AppSettings: {s.AppSettings}";
    }
}
