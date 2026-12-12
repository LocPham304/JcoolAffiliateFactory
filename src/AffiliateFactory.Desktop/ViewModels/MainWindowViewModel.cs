using System.Collections.ObjectModel;
using AffiliateFactory.Application.Services;
using AffiliateFactory.Core.Contracts;
using AffiliateFactory.Core.Enums;
using AffiliateFactory.Desktop.Mvvm;
using AffiliateFactory.Desktop.Navigation;

namespace AffiliateFactory.Desktop.ViewModels;

public sealed class NavigationItemViewModel(NavigationDescriptor descriptor, Action<NavigationSection> navigate) : ObservableObject
{
    private bool isActive;

    public NavigationSection Section => descriptor.Section;
    public string Code => descriptor.Code;
    public string Title => descriptor.Title;
    public string IconKey => descriptor.IconKey;
    public string TooltipText => $"{descriptor.Code} — {descriptor.Title} ({descriptor.ShortcutHint})";
    public RelayCommand NavigateCommand { get; } = new(() => navigate(descriptor.Section));

    public bool IsActive
    {
        get => isActive;
        set
        {
            if (SetProperty(ref isActive, value))
                OnPropertyChanged(nameof(ActiveTag));
        }
    }

    public string ActiveTag => IsActive ? "Active" : "";
}

public sealed class ShellFeedbackHub : ObservableObject, IShellFeedbackService
{
    private ToastNotification? activeToast;
    private DialogRequest? activeDialog;

    public ToastNotification? ActiveToast
    {
        get => activeToast;
        private set
        {
            if (SetProperty(ref activeToast, value))
                OnPropertyChanged(nameof(HasActiveToast));
        }
    }

    public DialogRequest? ActiveDialog
    {
        get => activeDialog;
        private set
        {
            if (SetProperty(ref activeDialog, value))
                OnPropertyChanged(nameof(HasActiveDialog));
        }
    }

    public bool HasActiveToast => ActiveToast != null;
    public bool HasActiveDialog => ActiveDialog != null;

    public void ShowToast(string title, string message, string severity = "Info") =>
        ActiveToast = new ToastNotification(title, message, severity);

    public void DismissToast() => ActiveToast = null;

    public void ShowDialog(string title, string message, string confirmLabel = "Đã hiểu") =>
        ActiveDialog = new DialogRequest(title, message, confirmLabel);

    public void ShowConfirmation(string title, string message, string confirmLabel, Func<Task> onConfirmAsync, bool isDestructive = true) =>
        ActiveDialog = new DialogRequest(title, message, confirmLabel, "Hủy", isDestructive, onConfirmAsync);

    public void DismissDialog() => ActiveDialog = null;
}

public sealed class MainWindowViewModel : ObservableObject
{
    private readonly INavigationService navigationService;
    private readonly IWorkerCoordinator workerCoordinator;
    private readonly ShellFeedbackHub feedbackHub;

    private bool isSidebarCollapsed;
    private string appVersion = $"v{AppBootstrapService.CurrentAppVersion}";
    private string dbStatusBarText = "SQLite: Đang khởi tạo...";
    private string aiStatusBarText = "Gemini: gemini-3.5-flash-lite (20/50k)";
    private string workerStatusBarText = "Worker: Idle";

    public MainWindowViewModel(
        INavigationService navigationService,
        IWorkerCoordinator workerCoordinator,
        ShellFeedbackHub feedbackHub)
    {
        this.navigationService = navigationService;
        this.workerCoordinator = workerCoordinator;
        this.feedbackHub = feedbackHub;

        NavigationItems = new ObservableCollection<NavigationItemViewModel>(
            this.navigationService.Destinations.Select(d => new NavigationItemViewModel(d, NavigateTo)));

        ToggleSidebarCommand = new RelayCommand(() => IsSidebarCollapsed = !IsSidebarCollapsed);
        RefreshCurrentPageCommand = new AsyncRelayCommand(RefreshCurrentPageAsync);
        DismissToastCommand = new RelayCommand(() => this.feedbackHub.DismissToast());
        DismissDialogCommand = new RelayCommand(() => this.feedbackHub.DismissDialog());
        ConfirmDialogCommand = new AsyncRelayCommand(ConfirmDialogAsync);

        NavigateD01Command = new RelayCommand(() => NavigateTo(NavigationSection.Dashboard));
        NavigateD02Command = new RelayCommand(() => NavigateTo(NavigationSection.Accounts));
        NavigateD03Command = new RelayCommand(() => NavigateTo(NavigationSection.Products));
        NavigateD04Command = new RelayCommand(() => NavigateTo(NavigationSection.AffiliateLinks));
        NavigateD05Command = new RelayCommand(() => NavigateTo(NavigationSection.Campaigns));
        NavigateD06Command = new RelayCommand(() => NavigateTo(NavigationSection.Content));
        NavigateD07Command = new RelayCommand(() => NavigateTo(NavigationSection.Opportunities));
        NavigateD08Command = new RelayCommand(() => NavigateTo(NavigationSection.Revenue));
        NavigateD09Command = new RelayCommand(() => NavigateTo(NavigationSection.ActivityLogs));
        NavigateD10Command = new RelayCommand(() => NavigateTo(NavigationSection.Settings));

        this.navigationService.NavigationChanged += (_, _) => HandleNavigationChanged();
        this.workerCoordinator.StatusChanged += OnWorkerStatusChanged;

        SyncActiveNavItem();
        ApplyWorkerBar(this.workerCoordinator.GetStatus());
    }

    public ObservableCollection<NavigationItemViewModel> NavigationItems { get; }
    public ShellFeedbackHub Feedback => feedbackHub;

    public ObservableObject CurrentViewModel => navigationService.CurrentViewModel;
    public string CurrentScreenCode => navigationService.CurrentDescriptor.Code;
    public string CurrentPageTitle => navigationService.CurrentDescriptor.Title;
    public string CurrentPageSubtitle => navigationService.CurrentDescriptor.Subtitle;

    public bool IsSidebarCollapsed
    {
        get => isSidebarCollapsed;
        set
        {
            if (SetProperty(ref isSidebarCollapsed, value))
                OnPropertyChanged(nameof(SidebarWidth));
        }
    }

    public double SidebarWidth => IsSidebarCollapsed ? 64 : 228;
    public string AppVersion { get => appVersion; private set => SetProperty(ref appVersion, value); }
    public string DbStatusBarText { get => dbStatusBarText; private set => SetProperty(ref dbStatusBarText, value); }
    public string AiStatusBarText { get => aiStatusBarText; private set => SetProperty(ref aiStatusBarText, value); }
    public string WorkerStatusBarText { get => workerStatusBarText; private set => SetProperty(ref workerStatusBarText, value); }

    public RelayCommand ToggleSidebarCommand { get; }
    public AsyncRelayCommand RefreshCurrentPageCommand { get; }
    public RelayCommand DismissToastCommand { get; }
    public RelayCommand DismissDialogCommand { get; }
    public AsyncRelayCommand ConfirmDialogCommand { get; }

    public RelayCommand NavigateD01Command { get; }
    public RelayCommand NavigateD02Command { get; }
    public RelayCommand NavigateD03Command { get; }
    public RelayCommand NavigateD04Command { get; }
    public RelayCommand NavigateD05Command { get; }
    public RelayCommand NavigateD06Command { get; }
    public RelayCommand NavigateD07Command { get; }
    public RelayCommand NavigateD08Command { get; }
    public RelayCommand NavigateD09Command { get; }
    public RelayCommand NavigateD10Command { get; }

    public async Task InitializeAsync(BootstrapSnapshot snapshot)
    {
        AppVersion = $"v{snapshot.AppVersion}";
        DbStatusBarText = $"SQLite: Sẵn sàng ({snapshot.Summary.AppliedMigrations} migration · Lần #{snapshot.StartupCount})";
        AiStatusBarText = $"Gemini: {snapshot.PreferredModel} ({snapshot.DailyCallLimit} lượt / {snapshot.DailyTokenLimit:N0} token)";

        if (CurrentViewModel is PageViewModelBase page)
            await page.EnsureLoadedAsync();
    }

    public void NavigateTo(NavigationSection section) => navigationService.NavigateTo(section);

    private void HandleNavigationChanged()
    {
        SyncActiveNavItem();
        OnPropertyChanged(nameof(CurrentViewModel));
        OnPropertyChanged(nameof(CurrentScreenCode));
        OnPropertyChanged(nameof(CurrentPageTitle));
        OnPropertyChanged(nameof(CurrentPageSubtitle));

        if (CurrentViewModel is PageViewModelBase page)
            _ = page.EnsureLoadedAsync();
    }

    private async Task RefreshCurrentPageAsync()
    {
        if (CurrentViewModel is PageViewModelBase page)
            await page.RefreshAsync();
    }

    private async Task ConfirmDialogAsync()
    {
        var dialog = feedbackHub.ActiveDialog;
        feedbackHub.DismissDialog();
        if (dialog?.OnConfirmAsync != null)
            await dialog.OnConfirmAsync();
    }

    private void SyncActiveNavItem()
    {
        foreach (var item in NavigationItems)
            item.IsActive = item.Section == navigationService.CurrentSection;
    }

    private void OnWorkerStatusChanged(object? sender, WorkerStatusSnapshot snapshot)
    {
        var dispatcher = System.Windows.Application.Current?.Dispatcher;
        if (dispatcher != null && !dispatcher.CheckAccess())
            dispatcher.BeginInvoke(() => ApplyWorkerBar(snapshot));
        else
            ApplyWorkerBar(snapshot);
    }

    private void ApplyWorkerBar(WorkerStatusSnapshot snapshot)
    {
        WorkerStatusBarText = snapshot.State switch
        {
            WorkerJobState.Idle => $"Worker: Idle ({snapshot.CompletedJobsCount} hoàn tất)",
            WorkerJobState.Running => $"Worker: Đang chạy {snapshot.CurrentJobName}",
            WorkerJobState.Stopping => "Worker: Đang dừng...",
            WorkerJobState.Stopped => "Worker: Đã dừng",
            WorkerJobState.Faulted => "Worker: Lỗi cô lập",
            _ => $"Worker: {snapshot.State}"
        };
    }
}
