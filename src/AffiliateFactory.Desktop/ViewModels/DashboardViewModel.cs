using System.Collections.ObjectModel;
using AffiliateFactory.Application.Services;
using AffiliateFactory.Core.Contracts;
using AffiliateFactory.Core.Entities;
using AffiliateFactory.Core.Enums;
using AffiliateFactory.Desktop.Mvvm;
using AffiliateFactory.Desktop.Navigation;
using Microsoft.Extensions.Logging;

namespace AffiliateFactory.Desktop.ViewModels;

public sealed class DashboardViewModel : PageViewModelBase
{
    private readonly ThreadsPublishingService publisher;
    private readonly FacebookPublishingService facebook;
    public string FacebookCaption { get; private set; } = "";
    private readonly AccountManagerService accounts;
    public string ThreadsCaption { get; private set; } = "";
    private readonly AppBootstrapService bootstrapService;
    private readonly IAppRepository repository;
    private readonly ProductService productService;
    private readonly AffiliateLinkService affiliateLinkService;
    private readonly ProductHunterService hunterService;
    private readonly ProductScoringService scoringService;
    public string ScoringCaption { get; private set; } = "";
    private readonly AIContentService contentService;
    private readonly IntegrationStatusService integrationStatusService;
    private readonly IWorkerCoordinator workerCoordinator;
    private readonly IShellFeedbackService feedback;
    private readonly ILogger<DashboardViewModel> logger;

    private string todayCommissionText = "Chưa khả dụng";
    private string todayCommissionCaption = "Chưa có nguồn đối soát hoa hồng được cấp phép";
    private string clickCountText = "Chưa khả dụng";
    private string clickCountCaption = "Muasam.pro chưa có API đồng bộ lượt nhấp";
    private string publishedPostsText = "0";
    private string publishedPostsCaption = "Chưa có bài đăng thật (0 bản ghi dry run)";
    private string activeCampaignsText = "0";
    private string activeCampaignsCaption = "Chưa kích hoạt · Bộ lập lịch thuộc T05+";
    private string catalogProductsCountText = "0";
    private string catalogAffiliateCoverageText = "0 sản phẩm có link · 0 liên kết Affiliate";
    private string hunterSummaryCaption = "Hunter: 0 ứng viên · 0 chờ duyệt · 0 trùng · 0 đã nhập";
    private string contentDraftsCountText = "0";
    private string contentDraftsBreakdownText = "0 chờ duyệt · 0 đã duyệt nội bộ";
    private string aiUsageTodayText = "0 / 20 lượt";
    private string aiUsageTokensCaption = "0 / 50,000 token · 0 cache hit";
    private string workerStatusLabel = "Idle";
    private string workerStatusDetail = "Không tự động chạy khi mở ứng dụng · Đã hoàn tất 0 tác vụ cục bộ";
    private string campaignNote = "Các nút điều khiển chiến dịch bị khóa an toàn cho đến khi bộ lập lịch và kết nối mạng xã hội được cấp phép hoàn tất.";
    private bool isWorkerRunning;

    public DashboardViewModel(
        ThreadsPublishingService publisher,
        FacebookPublishingService facebook,
        AppBootstrapService bootstrapService,
        IAppRepository repository,
        ProductService productService,
        AffiliateLinkService affiliateLinkService,
        ProductHunterService hunterService,
        ProductScoringService scoringService,
        ScoringViewModel scoring,
        AIContentService contentService,
        IntegrationStatusService integrationStatusService,
        AccountManagerService accountManagerService,
        IWorkerCoordinator workerCoordinator,
        IShellFeedbackService feedback,
        ILogger<DashboardViewModel> logger)
        : base(NavigationService.AllDestinations.First(d => d.Section == NavigationSection.Dashboard))
    {
        this.publisher = publisher;
        this.facebook = facebook;
        facebook.Changed += () => _ = RefreshAsync();
        accounts = accountManagerService;
        publisher.Changed += () => _ = RefreshAsync();
        this.bootstrapService = bootstrapService;
        this.repository = repository;
        this.productService = productService;
        this.affiliateLinkService = affiliateLinkService;
        this.hunterService = hunterService;
        this.scoringService = scoringService;
        scoring.Changed += (_, _) => _ = RefreshAsync();
        this.contentService = contentService;
        this.integrationStatusService = integrationStatusService;
        this.workerCoordinator = workerCoordinator;
        this.feedback = feedback;
        this.logger = logger;

        IntegrationStatuses = [];
        RecentActivities = [];

        // Campaign controls remain strictly disabled until campaign engine exists (T03 §5)
        StartCampaignCommand = new RelayCommand(() => { }, () => false);
        PauseCampaignCommand = new RelayCommand(() => { }, () => false);
        ResumeCampaignCommand = new RelayCommand(() => { }, () => false);
        StopCampaignCommand = new RelayCommand(() => { }, () => false);

        RecordSmokeCheckCommand = new AsyncRelayCommand(RecordSmokeCheckAsync, onError: HandleActionError);
        RunWorkerCheckCommand = new AsyncRelayCommand(RunWorkerCheckAsync, () => !IsWorkerRunning, HandleActionError);
        StopWorkerCommand = new AsyncRelayCommand(StopWorkerAsync, () => IsWorkerRunning, HandleActionError);

        this.workerCoordinator.StatusChanged += OnWorkerStatusChanged;
        accountManagerService.AccountsChanged += (_, _) => _ = RefreshAsync();
        this.productService.CatalogChanged += (_, _) => _ = RefreshAsync();
        this.affiliateLinkService.LinksChanged += (_, _) => _ = RefreshAsync();
        this.hunterService.CandidatesChanged += (_, _) => _ = RefreshAsync();
        this.contentService.DraftsChanged += (_, _) => _ = RefreshAsync();
        ApplyWorkerSnapshot(this.workerCoordinator.GetStatus());
    }

    public ObservableCollection<IntegrationStatusItem> IntegrationStatuses { get; }
    public ObservableCollection<ActivityLogEntry> RecentActivities { get; }

    public RelayCommand StartCampaignCommand { get; }
    public RelayCommand PauseCampaignCommand { get; }
    public RelayCommand ResumeCampaignCommand { get; }
    public RelayCommand StopCampaignCommand { get; }

    public AsyncRelayCommand RecordSmokeCheckCommand { get; }
    public AsyncRelayCommand RunWorkerCheckCommand { get; }
    public AsyncRelayCommand StopWorkerCommand { get; }

    public string TodayCommissionText { get => todayCommissionText; private set => SetProperty(ref todayCommissionText, value); }
    public string TodayCommissionCaption { get => todayCommissionCaption; private set => SetProperty(ref todayCommissionCaption, value); }
    public string ClickCountText { get => clickCountText; private set => SetProperty(ref clickCountText, value); }
    public string ClickCountCaption { get => clickCountCaption; private set => SetProperty(ref clickCountCaption, value); }
    public string PublishedPostsText { get => publishedPostsText; private set => SetProperty(ref publishedPostsText, value); }
    public string PublishedPostsCaption { get => publishedPostsCaption; private set => SetProperty(ref publishedPostsCaption, value); }
    public string ActiveCampaignsText { get => activeCampaignsText; private set => SetProperty(ref activeCampaignsText, value); }
    public string ActiveCampaignsCaption { get => activeCampaignsCaption; private set => SetProperty(ref activeCampaignsCaption, value); }
    public string CatalogProductsCountText { get => catalogProductsCountText; private set => SetProperty(ref catalogProductsCountText, value); }
    public string CatalogAffiliateCoverageText { get => catalogAffiliateCoverageText; private set => SetProperty(ref catalogAffiliateCoverageText, value); }
    public string HunterSummaryCaption { get => hunterSummaryCaption; private set => SetProperty(ref hunterSummaryCaption, value); }
    public string ContentDraftsCountText { get => contentDraftsCountText; private set => SetProperty(ref contentDraftsCountText, value); }
    public string ContentDraftsBreakdownText { get => contentDraftsBreakdownText; private set => SetProperty(ref contentDraftsBreakdownText, value); }
    public string AiUsageTodayText { get => aiUsageTodayText; private set => SetProperty(ref aiUsageTodayText, value); }
    public string AiUsageTokensCaption { get => aiUsageTokensCaption; private set => SetProperty(ref aiUsageTokensCaption, value); }
    public string WorkerStatusLabel { get => workerStatusLabel; private set => SetProperty(ref workerStatusLabel, value); }
    public string WorkerStatusDetail { get => workerStatusDetail; private set => SetProperty(ref workerStatusDetail, value); }
    public string CampaignNote { get => campaignNote; private set => SetProperty(ref campaignNote, value); }

    public bool IsWorkerRunning
    {
        get => isWorkerRunning;
        private set
        {
            if (SetProperty(ref isWorkerRunning, value))
            {
                RunWorkerCheckCommand.NotifyCanExecuteChanged();
                StopWorkerCommand.NotifyCanExecuteChanged();
            }
        }
    }

    public bool HasRecentActivities => RecentActivities.Count > 0;

    protected override async Task LoadCoreAsync(CancellationToken ct)
    {
        var catalogMetrics = await productService.GetSummaryMetricsAsync(ct);
        CatalogProductsCountText = catalogMetrics.TotalActiveProducts.ToString();
        CatalogAffiliateCoverageText = $"{catalogMetrics.ProductsWithAffiliateLinks} SP có link · {catalogMetrics.TotalActiveAffiliateLinks} link Affiliate";

        var hunterMetrics = await hunterService.GetSummaryMetricsAsync(ct);
        HunterSummaryCaption = $"Hunter: {hunterMetrics.TotalActiveCandidates} ứng viên · {hunterMetrics.AwaitingReviewCount} chờ duyệt · {hunterMetrics.DuplicateCount} trùng · {hunterMetrics.ImportedCount} đã nhập";

        var scores = await scoringService.LoadAsync(ct);
        ScoringCaption = $"{scores.Scored} đã chấm   ·   {scores.High} ưu tiên cao   ·   {scores.Missing} thiếu dữ liệu   ·   {scores.Stale} cần tính lại   ·   {scores.Blocked} bị chặn   ·   {scores.AiRuns - scores.Hits} kết quả AI + {scores.Hits} cache";
        OnPropertyChanged(nameof(ScoringCaption));
        var history = await publisher.HistoryAsync(ct);
        var all = await accounts.GetAllAccountsAsync(ct);
        var account = all.Single(a => a.Platform == PlatformType.Threads);
        var fb = all.Single(a => a.Platform == PlatformType.Facebook);
        var posts = await facebook.HistoryAsync(ct);
        FacebookCaption = $"Facebook   ·   {(fb.Status == ConnectionStatus.Connected ? 1 : 0)} Trang kết nối   ·   " +
            $"{ProviderCardViewModel.FormatStatus(fb.Status)}   ·   {posts.Count(x => x.Status == PublishingStatus.Published)} đã đăng   ·   " +
            $"{posts.Count(x => x.Status is PublishingStatus.Failed or PublishingStatus.PermissionRequired or PublishingStatus.Blocked)} thất bại   ·   " +
            $"{posts.Count(x => x.Status is PublishingStatus.OutcomeUnknown or PublishingStatus.Publishing)} chờ đối soát";
        OnPropertyChanged(nameof(FacebookCaption));
        var connected = account.Status == ConnectionStatus.Connected;
        var ready = (await publisher.SourcesAsync(ct)).Where(x => x.Draft != null).Select(x => x.Review(x.Body))
            .Count(p => p.Errors.Length == 0 && !history.Any(i => i.AccountId == account.ExternalAccountId &&
                i.Digest == p.Hash && i.Status is PublishingStatus.Published or PublishingStatus.Publishing or PublishingStatus.OutcomeUnknown));
        var failed = history.Count(x => x.Status is PublishingStatus.Failed or PublishingStatus.PermissionRequired or PublishingStatus.Blocked);
        var pending = history.Count(x => x.Status is PublishingStatus.OutcomeUnknown or PublishingStatus.Publishing);
        ThreadsCaption = $"Threads   ·   {(connected ? 1 : 0)} kết nối   ·   {ready} nháp đủ điều kiện nội dung   ·   " +
            $"{history.Count(x => x.Status == PublishingStatus.Published)} đã đăng   ·   {failed} thất bại   ·   {pending} chờ xác minh";
        if (history.MaxBy(x => x.LastAttemptUtc) is { } last)
            ThreadsCaption += $"   ·   Gần nhất {last.LastAttemptUtc.LocalDateTime:dd/MM HH:mm}  {last.StatusLabel}";
        OnPropertyChanged(nameof(ThreadsCaption));
        var contentMetrics = await contentService.GetSummaryMetricsAsync(ct);
        ContentDraftsCountText = contentMetrics.TotalActiveDrafts.ToString();
        ContentDraftsBreakdownText = $"{contentMetrics.AwaitingReviewCount} chờ duyệt · {contentMetrics.ApprovedDryOnlyCount} đã duyệt nội bộ";

        var aiUsage = await contentService.GetUsageSummaryAsync(ct);
        AiUsageTodayText = $"{aiUsage.GenerationsUsed} / {aiUsage.DailyCallLimit} lượt";
        AiUsageTokensCaption = $"{aiUsage.ActualTotalTokens:N0} / {aiUsage.DailyTokenLimit:N0} token · {aiUsage.CacheHits} cache hit";

        var receipts = await repository.GetPublishingReceiptsAsync(ct);
        var livePublished = receipts.Count(r => !r.IsDryRun && r.Status == PublishingStatus.Published);
        var dryRuns = receipts.Count(r => r.IsDryRun);

        TodayCommissionText = "Chưa khả dụng";
        TodayCommissionCaption = "Chưa xác nhận quyền hoa hồng bên thứ ba (vyto.muasam.pro)";
        ClickCountText = "Chưa khả dụng";
        ClickCountCaption = "Chưa có API đồng bộ lượt nhấp hợp lệ";
        PublishedPostsText = livePublished.ToString();
        PublishedPostsCaption = livePublished == 0
            ? $"Chưa đăng thật · {dryRuns} bản ghi dry run cục bộ"
            : $"{livePublished} bài đã xác nhận · {dryRuns} dry run";
        ActiveCampaignsText = "0";
        ActiveCampaignsCaption = "Chưa kích hoạt · Bộ lập lịch chiến dịch thuộc T05+";

        IntegrationStatuses.Clear();
        foreach (var item in await integrationStatusService.GetCurrentStatusesAsync(ct))
            IntegrationStatuses.Add(item);

        var logs = await repository.GetRecentActivityLogsAsync(8, ct);
        RecentActivities.Clear();
        foreach (var log in logs)
            RecentActivities.Add(log);
        OnPropertyChanged(nameof(HasRecentActivities));
    }

    private async Task RecordSmokeCheckAsync()
    {
        var snapshot = await bootstrapService.RecordSmokeCheckAsync();
        await RefreshAsync();
        feedback.ShowToast(
            "Đã lưu SQLite cục bộ",
            $"Ghi dấu kiểm tra thành công (tổng {snapshot.Summary.ActivityLogs} bản ghi nhật ký, không gọi mạng).",
            "Success");
    }

    private async Task RunWorkerCheckAsync()
    {
        var corr = await workerCoordinator.RunJobAsync("KiemTraWorkerCucBo", async ct =>
        {
            await Task.Delay(TimeSpan.FromMilliseconds(750), ct);
        });
        feedback.ShowToast("Worker nền hoạt động ổn định", $"Hoàn tất tác vụ kiểm tra cục bộ (Corr: {corr}).", "Success");
    }

    private async Task StopWorkerAsync()
    {
        await workerCoordinator.StopCurrentJobAsync();
        feedback.ShowToast("Đã dừng Worker nền", "Tác vụ nền hiện tại đã được hủy an toàn qua CancellationToken.", "Warning");
    }

    private void OnWorkerStatusChanged(object? sender, WorkerStatusSnapshot snapshot)
    {
        var dispatcher = System.Windows.Application.Current?.Dispatcher;
        if (dispatcher != null && !dispatcher.CheckAccess())
            dispatcher.BeginInvoke(() => ApplyWorkerSnapshot(snapshot));
        else
            ApplyWorkerSnapshot(snapshot);
    }

    private void ApplyWorkerSnapshot(WorkerStatusSnapshot snapshot)
    {
        IsWorkerRunning = snapshot.State == WorkerJobState.Running;
        WorkerStatusLabel = snapshot.State switch
        {
            WorkerJobState.Idle => "Idle",
            WorkerJobState.Running => "Đang chạy",
            WorkerJobState.Stopping => "Đang dừng",
            WorkerJobState.Stopped => "Đã dừng",
            WorkerJobState.Faulted => "Lỗi cô lập",
            _ => snapshot.State.ToString()
        };
        WorkerStatusDetail = snapshot.State switch
        {
            WorkerJobState.Idle => $"Không tự động chạy khi mở · Đã hoàn tất {snapshot.CompletedJobsCount} tác vụ cục bộ",
            WorkerJobState.Running => $"Tác vụ: {snapshot.CurrentJobName} · Corr: {snapshot.LastCorrelationId}",
            WorkerJobState.Stopping => "Đang chờ CancellationToken dừng an toàn...",
            WorkerJobState.Stopped => "Tác vụ đã dừng an toàn theo yêu cầu",
            WorkerJobState.Faulted => $"Lỗi cô lập: {snapshot.LastErrorMessage}",
            _ => ""
        };
    }

    private void HandleActionError(Exception ex)
    {
        logger.LogError(ex, "[Event:DASHBOARD_ACTION_ERROR] Lỗi thao tác trên màn hình Tổng quan.");
        feedback.ShowToast("Thao tác không thành công", "Phát sinh lỗi cục bộ. Chi tiết đã được lọc bí mật và ghi log.", "Error");
    }
}
