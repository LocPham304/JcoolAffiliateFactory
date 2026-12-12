using System.Collections.ObjectModel;
using AffiliateFactory.Application.Services;
using AffiliateFactory.Core.Contracts;
using AffiliateFactory.Core.Entities;
using AffiliateFactory.Desktop.Mvvm;
using AffiliateFactory.Desktop.Navigation;

namespace AffiliateFactory.Desktop.ViewModels;

public sealed record AccountProviderCard(
    string PlatformName,
    string DisplayName,
    string StatusBadge,
    string Severity,
    string ConfigurationNote,
    string ActionLabel);

public sealed class AccountsViewModel : PageViewModelBase
{
    private readonly IAppRepository repository;
    private readonly IntegrationStatusService integrationStatusService;

    public AccountsViewModel(IAppRepository repository, IntegrationStatusService integrationStatusService)
        : base(NavigationService.AllDestinations.First(d => d.Section == NavigationSection.Accounts))
    {
        this.repository = repository;
        this.integrationStatusService = integrationStatusService;
        Providers = [];
        ConfigurePlaceholderCommand = new RelayCommand(() => { }, () => false);
    }

    public ObservableCollection<AccountProviderCard> Providers { get; }
    public RelayCommand ConfigurePlaceholderCommand { get; }

    protected override async Task LoadCoreAsync(CancellationToken ct)
    {
        var accounts = await repository.GetAccountsAsync(ct);
        var statuses = integrationStatusService.GetCurrentStatuses();

        Providers.Clear();
        Providers.Add(new AccountProviderCard(
            "Google Gemini (IAIProvider)",
            accounts.FirstOrDefault(a => a.Id == "acc-gemini")?.DisplayName ?? "Google Gemini (Free Tier)",
            statuses[0].StatusLabel,
            "Warning",
            "Yêu cầu cấu hình khóa thay thế và xác minh model Free Tier (gemini-3.5-flash-lite, trần 20 lượt / 50.000 token/ngày). Không tự di chuyển khóa cũ từ T00.",
            "Cấu hình khóa API (T04)"));

        Providers.Add(new AccountProviderCard(
            "Muasam.pro (vyto.muasam.pro)",
            accounts.FirstOrDefault(a => a.Id == "acc-muasam")?.DisplayName ?? "vyto.muasam.pro (Nhập tay)",
            "MANUAL ONLY / BLOCKED",
            "Warning",
            "Chưa có API chính thức, chưa được cấp phép tự động hóa Playwright và chưa xác nhận quyền hoa hồng bên thứ ba. Giữ quy trình nhập tay.",
            "Chế độ nhập tay"));

        Providers.Add(new AccountProviderCard(
            "Threads (Official Threads API)",
            accounts.FirstOrDefault(a => a.Id == "acc-threads")?.DisplayName ?? "Threads (Chờ Meta App)",
            "REQUIRES PERMISSION",
            "Error",
            "Cần Meta Developer App, Redirect HTTPS hợp lệ và tài khoản Threads Tester (threads_basic, threads_content_publish) để xác thực OAuth thật.",
            "Kết nối OAuth (T04)"));

        Providers.Add(new AccountProviderCard(
            "Facebook Pages (Graph API v27.0)",
            accounts.FirstOrDefault(a => a.Id == "acc-facebook")?.DisplayName ?? "Facebook Page (Chờ Meta App)",
            "REQUIRES PERMISSION",
            "Error",
            "Chỉ hỗ trợ Facebook Page được quản lý có tác vụ CREATE_CONTENT (pages_show_list, pages_read_engagement, pages_manage_posts). Không hỗ trợ trang cá nhân/Group.",
            "Chọn Page quản lý (T04)"));
    }
}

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
    private readonly ICredentialStore credentialStore;
    private readonly IShellFeedbackService feedback;

    private string aiProviderName = "Google Gemini (IAIProvider)";
    private string preferredModel = "gemini-3.5-flash-lite";
    private string quotaSummary = "20 lượt tạo / 50.000 token mỗi ngày Pacific · Không bật billing";
    private string keyStatus = "Chưa có khóa cục bộ trong kho sản phẩm";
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
        ICredentialStore credentialStore,
        IShellFeedbackService feedback)
        : base(NavigationService.AllDestinations.First(d => d.Section == NavigationSection.Settings))
    {
        this.bootstrapService = bootstrapService;
        this.credentialStore = credentialStore;
        this.feedback = feedback;

        SaveKeyPlaceholderCommand = new RelayCommand(() => { }, () => false);
        PreviewDialogCommand = new RelayCommand(() =>
            this.feedback.ShowDialog(
                "Hộp thoại hệ thống (Design System T03)",
                "Các thao tác quản lý khóa API, OAuth thật và tự động hóa chiến dịch đang bị khóa an toàn theo phạm vi T03 và sẽ được triển khai ở các giai đoạn tiếp theo.",
                "Đóng"));
        PreviewToastCommand = new RelayCommand(() =>
            this.feedback.ShowToast(
                "Thông báo hệ thống",
                "Mẫu Toast Notification của Design System T03 đang hoạt động bình thường.",
                "Info"));
    }

    public RelayCommand SaveKeyPlaceholderCommand { get; }
    public RelayCommand PreviewDialogCommand { get; }
    public RelayCommand PreviewToastCommand { get; }

    public string AiProviderName { get => aiProviderName; private set => SetProperty(ref aiProviderName, value); }
    public string PreferredModel { get => preferredModel; private set => SetProperty(ref preferredModel, value); }
    public string QuotaSummary { get => quotaSummary; private set => SetProperty(ref quotaSummary, value); }
    public string KeyStatus { get => keyStatus; private set => SetProperty(ref keyStatus, value); }
    public string StorageSummary { get => storageSummary; private set => SetProperty(ref storageSummary, value); }
    public string MigrationsSummary { get => migrationsSummary; private set => SetProperty(ref migrationsSummary, value); }
    public string TableCountsSummary { get => tableCountsSummary; private set => SetProperty(ref tableCountsSummary, value); }
    public bool NoStartupNetworkCalls { get => noStartupNetworkCalls; set => SetProperty(ref noStartupNetworkCalls, value); }
    public bool ManualReviewRequired { get => manualReviewRequired; set => SetProperty(ref manualReviewRequired, value); }
    public bool LogRedactionEnabled { get => logRedactionEnabled; set => SetProperty(ref logRedactionEnabled, value); }

    protected override async Task LoadCoreAsync(CancellationToken ct)
    {
        var snapshot = await bootstrapService.ReadSnapshotAsync(ct);
        PreferredModel = snapshot.PreferredModel;
        QuotaSummary = $"{snapshot.DailyCallLimit} lượt tạo / {snapshot.DailyTokenLimit:N0} token mỗi ngày Pacific · Không bật billing";
        KeyStatus = credentialStore.HasSecret(IntegrationStatusService.GeminiApiKeyName)
            ? "Đã lưu khóa mã hóa DPAPI CurrentUser cục bộ"
            : "Chưa nhập khóa sản phẩm mới (không tự di chuyển khóa T00 cũ)";
        MigrationsSummary = string.Join(", ", snapshot.AppliedMigrations);
        var s = snapshot.Summary;
        TableCountsSummary =
            $"Accounts: {s.Accounts} · Products: {s.Products} · AffiliateLinks: {s.AffiliateLinks} · ContentDrafts: {s.ContentDrafts} · Opportunities: {s.Opportunities} · ReplyDrafts: {s.ReplyDrafts} · PublishingReceipts: {s.PublishingReceipts} · AIUsages: {s.AiUsageRecords} · ActivityLogs: {s.ActivityLogs} · AppSettings: {s.AppSettings}";
    }
}
