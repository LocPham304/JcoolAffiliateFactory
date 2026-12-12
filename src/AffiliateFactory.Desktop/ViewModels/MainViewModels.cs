using System.Collections.ObjectModel;
using System.Windows;
using AffiliateFactory.Application.Services;
using AffiliateFactory.Core.Contracts;
using AffiliateFactory.Core.Entities;
using AffiliateFactory.Core.Enums;
using AffiliateFactory.Desktop.Mvvm;
using AffiliateFactory.Desktop.Navigation;
using Microsoft.Extensions.Logging;

namespace AffiliateFactory.Desktop.ViewModels;

public sealed class OverviewViewModel : ObservableObject
{
    private readonly AppBootstrapService bootstrapService;
    private readonly IntegrationStatusService integrationStatusService;
    private readonly IWorkerCoordinator workerCoordinator;
    private readonly ILogger<OverviewViewModel> logger;

    private string appVersion = AppBootstrapService.CurrentAppVersion;
    private string startupInfo = "Đang khởi tạo...";
    private string databaseStatus = "Đang kiểm tra SQLite...";
    private string geminiConfigSummary = "gemini-3.5-flash-lite · 20 lượt / 50.000 token/ngày";
    private string workerStatusText = "Idle · Không tự động chạy khi mở";
    private string lastSmokeCheckText = "Chưa ghi dấu kiểm tra thủ công";
    private string feedbackMessage = "Nền tảng T02 đã sẵn sàng. Không phát sinh yêu cầu mạng tự động khi mở ứng dụng.";
    private bool isWorkerRunning;

    public OverviewViewModel(
        AppBootstrapService bootstrapService,
        IntegrationStatusService integrationStatusService,
        IWorkerCoordinator workerCoordinator,
        ILogger<OverviewViewModel> logger)
    {
        this.bootstrapService = bootstrapService;
        this.integrationStatusService = integrationStatusService;
        this.workerCoordinator = workerCoordinator;
        this.logger = logger;

        IntegrationStatuses = new ObservableCollection<IntegrationStatusItem>();
        RecordSmokeCheckCommand = new AsyncRelayCommand(RecordSmokeCheckAsync, onError: HandleError);
        RunWorkerSelfCheckCommand = new AsyncRelayCommand(RunWorkerSelfCheckAsync, () => !IsWorkerRunning, HandleError);
        StopWorkerCommand = new AsyncRelayCommand(StopWorkerAsync, () => IsWorkerRunning, HandleError);

        this.workerCoordinator.StatusChanged += OnWorkerStatusChanged;
        ApplyWorkerSnapshot(this.workerCoordinator.GetStatus());
    }

    public ObservableCollection<IntegrationStatusItem> IntegrationStatuses { get; }
    public AsyncRelayCommand RecordSmokeCheckCommand { get; }
    public AsyncRelayCommand RunWorkerSelfCheckCommand { get; }
    public AsyncRelayCommand StopWorkerCommand { get; }

    public string AppVersion { get => appVersion; private set => SetProperty(ref appVersion, value); }
    public string StartupInfo { get => startupInfo; private set => SetProperty(ref startupInfo, value); }
    public string DatabaseStatus { get => databaseStatus; private set => SetProperty(ref databaseStatus, value); }
    public string GeminiConfigSummary { get => geminiConfigSummary; private set => SetProperty(ref geminiConfigSummary, value); }
    public string WorkerStatusText { get => workerStatusText; private set => SetProperty(ref workerStatusText, value); }
    public string LastSmokeCheckText { get => lastSmokeCheckText; private set => SetProperty(ref lastSmokeCheckText, value); }
    public string FeedbackMessage { get => feedbackMessage; private set => SetProperty(ref feedbackMessage, value); }

    public bool IsWorkerRunning
    {
        get => isWorkerRunning;
        private set
        {
            if (SetProperty(ref isWorkerRunning, value))
            {
                RunWorkerSelfCheckCommand.NotifyCanExecuteChanged();
                StopWorkerCommand.NotifyCanExecuteChanged();
            }
        }
    }

    public event EventHandler? DataUpdated;

    public void ApplySnapshot(BootstrapSnapshot snapshot)
    {
        AppVersion = $"v{snapshot.AppVersion}";
        StartupInfo = $"Lần khởi động #{snapshot.StartupCount} · {snapshot.LastStartupUtc:yyyy-MM-dd HH:mm:ss} UTC";
        DatabaseStatus = $"SQLite sẵn sàng · 10 bảng · {snapshot.Summary.AppliedMigrations} migration ({string.Join(", ", snapshot.AppliedMigrations)})";
        GeminiConfigSummary = $"Ưu tiên {snapshot.PreferredModel} · Trần {snapshot.DailyCallLimit} lượt / {snapshot.DailyTokenLimit:N0} token/ngày · Không billing";
        LastSmokeCheckText = string.IsNullOrWhiteSpace(snapshot.LastSmokeCheckUtc)
            ? "Chưa ghi dấu kiểm tra thủ công"
            : $"Lần kiểm tra gần nhất: {snapshot.LastSmokeCheckUtc}";

        IntegrationStatuses.Clear();
        foreach (var item in integrationStatusService.GetCurrentStatuses())
            IntegrationStatuses.Add(item);
    }

    private async Task RecordSmokeCheckAsync()
    {
        var snapshot = await bootstrapService.RecordSmokeCheckAsync();
        ApplySnapshot(snapshot);
        FeedbackMessage = $"Đã lưu dấu kiểm tra vào SQLite thành công (tổng {snapshot.Summary.ActivityLogs} bản ghi nhật ký cục bộ).";
        DataUpdated?.Invoke(this, EventArgs.Empty);
    }

    private async Task RunWorkerSelfCheckAsync()
    {
        FeedbackMessage = "Đang chạy tác vụ tự kiểm tra Worker nền cục bộ (không gọi mạng)...";
        var correlationId = await workerCoordinator.RunJobAsync("KiemTraNenCucBo", async ct =>
        {
            await Task.Delay(TimeSpan.FromMilliseconds(900), ct);
        });
        FeedbackMessage = $"Worker nền hoàn tất kiểm tra cục bộ an toàn (CorrelationId: {correlationId}).";
        DataUpdated?.Invoke(this, EventArgs.Empty);
    }

    private async Task StopWorkerAsync()
    {
        await workerCoordinator.StopCurrentJobAsync();
        FeedbackMessage = "Đã gửi yêu cầu dừng an toàn tới Worker nền.";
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
        WorkerStatusText = snapshot.State switch
        {
            WorkerJobState.Idle => $"Idle · Đã hoàn tất {snapshot.CompletedJobsCount} tác vụ cục bộ · Không tự chạy khi mở",
            WorkerJobState.Running => $"Đang chạy: {snapshot.CurrentJobName} (Corr: {snapshot.LastCorrelationId})",
            WorkerJobState.Stopping => "Đang dừng an toàn...",
            WorkerJobState.Stopped => "Đã dừng an toàn",
            WorkerJobState.Faulted => $"Lỗi cô lập: {snapshot.LastErrorMessage}",
            _ => snapshot.State.ToString()
        };
    }

    private void HandleError(Exception ex)
    {
        logger.LogError(ex, "[Event:UI_ACTION_ERROR] Lỗi thao tác trên màn hình tổng quan.");
        FeedbackMessage = "Phát sinh lỗi cục bộ khi thực hiện thao tác. Chi tiết đã được ghi nhận và lọc bí mật.";
    }
}

public sealed class DiagnosticsViewModel(IAppRepository repository, AppBootstrapService bootstrapService) : ObservableObject
{
    private string storageSummary =
        @"SQLite: %LOCALAPPDATA%\JcoolAffiliateFactory\App\jcool.db  |  DPAPI: %LOCALAPPDATA%\JcoolAffiliateFactory\App\credentials\credentials.dpapi  |  Logs: %LOCALAPPDATA%\JcoolAffiliateFactory\App\logs\app-.log";
    private string tableCountsSummary = "Đang tải thống kê bảng...";

    public ObservableCollection<ActivityLogEntry> RecentLogs { get; } = [];
    public string StorageSummary { get => storageSummary; private set => SetProperty(ref storageSummary, value); }
    public string TableCountsSummary { get => tableCountsSummary; private set => SetProperty(ref tableCountsSummary, value); }

    public async Task RefreshAsync(CancellationToken ct = default)
    {
        var snapshot = await bootstrapService.ReadSnapshotAsync(ct);
        var s = snapshot.Summary;
        TableCountsSummary =
            $"Accounts: {s.Accounts} | Products: {s.Products} | AffiliateLinks: {s.AffiliateLinks} | ContentDrafts: {s.ContentDrafts} | Opportunities: {s.Opportunities} | ReplyDrafts: {s.ReplyDrafts} | PublishingReceipts: {s.PublishingReceipts} | AIUsages: {s.AiUsageRecords} | ActivityLogs: {s.ActivityLogs} | AppSettings: {s.AppSettings}";

        var logs = await repository.GetRecentActivityLogsAsync(15, ct);
        RecentLogs.Clear();
        foreach (var log in logs)
            RecentLogs.Add(log);
    }
}

public sealed class MainWindowViewModel : ObservableObject
{
    private readonly INavigationService navigationService;
    private readonly OverviewViewModel overviewViewModel;
    private readonly DiagnosticsViewModel diagnosticsViewModel;
    private readonly AppBootstrapService bootstrapService;

    private string appVersionBadge = $"v{AppBootstrapService.CurrentAppVersion}";

    public MainWindowViewModel(
        INavigationService navigationService,
        OverviewViewModel overviewViewModel,
        DiagnosticsViewModel diagnosticsViewModel,
        AppBootstrapService bootstrapService)
    {
        this.navigationService = navigationService;
        this.overviewViewModel = overviewViewModel;
        this.diagnosticsViewModel = diagnosticsViewModel;
        this.bootstrapService = bootstrapService;

        NavigateOverviewCommand = new RelayCommand(() => Navigate(NavigationSection.Overview));
        NavigateDiagnosticsCommand = new RelayCommand(() => Navigate(NavigationSection.Diagnostics));

        this.navigationService.NavigationChanged += (_, _) =>
        {
            OnPropertyChanged(nameof(CurrentViewModel));
            OnPropertyChanged(nameof(OverviewNavTag));
            OnPropertyChanged(nameof(DiagnosticsNavTag));
            if (this.navigationService.CurrentSection == NavigationSection.Diagnostics)
                _ = diagnosticsViewModel.RefreshAsync();
        };

        this.overviewViewModel.DataUpdated += (_, _) => _ = diagnosticsViewModel.RefreshAsync();
    }

    public ObservableObject CurrentViewModel => navigationService.CurrentViewModel;
    public string OverviewNavTag => navigationService.CurrentSection == NavigationSection.Overview ? "Active" : "";
    public string DiagnosticsNavTag => navigationService.CurrentSection == NavigationSection.Diagnostics ? "Active" : "";
    public string AppVersionBadge { get => appVersionBadge; private set => SetProperty(ref appVersionBadge, value); }

    public RelayCommand NavigateOverviewCommand { get; }
    public RelayCommand NavigateDiagnosticsCommand { get; }

    public async Task InitializeAsync(BootstrapSnapshot initialSnapshot)
    {
        AppVersionBadge = $"v{initialSnapshot.AppVersion}";
        overviewViewModel.ApplySnapshot(initialSnapshot);
        await diagnosticsViewModel.RefreshAsync();
    }

    public async Task ReloadAsync()
    {
        var snapshot = await bootstrapService.ReadSnapshotAsync();
        await InitializeAsync(snapshot);
    }

    private void Navigate(NavigationSection section) => navigationService.NavigateTo(section);
}
