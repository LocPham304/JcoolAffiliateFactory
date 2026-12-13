using System.Collections.ObjectModel;
using System.Diagnostics;
using AffiliateFactory.Application.Services;
using AffiliateFactory.Core.Contracts;
using AffiliateFactory.Core.Enums;
using AffiliateFactory.Desktop.Mvvm;
using AffiliateFactory.Desktop.Navigation;

namespace AffiliateFactory.Desktop.ViewModels;

public sealed class ProviderCardViewModel(AccountOverview overview, Action<PlatformType> select) : ObservableObject
{
    private bool isSelected;

    public PlatformType Platform => overview.Platform;
    public string Title => overview.Platform switch
    {
        PlatformType.Gemini => "Google Gemini",
        PlatformType.MuasamPro => "Muasam.pro",
        PlatformType.Threads => "Threads",
        PlatformType.Facebook => "Facebook Pages",
        _ => overview.Platform.ToString()
    };

    public string Subtitle => overview.SelectedTarget;
    public ConnectionStatus Status => overview.Status;
    public string StatusLabel => FormatStatus(overview.Status);
    public string Severity => MapSeverity(overview.Status);
    public string LastVerifiedText => overview.LastVerifiedUtc is { } dt
        ? $"Xác minh: {dt:yyyy-MM-dd HH:mm} UTC"
        : "Chưa xác minh trực tuyến";
    public string CapabilitiesSummary => overview.CapabilitiesSummary;
    public RelayCommand SelectCommand { get; } = new(() => select(overview.Platform));

    public bool IsSelected
    {
        get => isSelected;
        set
        {
            if (SetProperty(ref isSelected, value))
                OnPropertyChanged(nameof(SelectedTag));
        }
    }

    public string SelectedTag => IsSelected ? "Selected" : "";

    public static string FormatStatus(ConnectionStatus status) => status switch
    {
        ConnectionStatus.NotConfigured => "CHƯA CẤU HÌNH",
        ConnectionStatus.Configured => "ĐÃ LƯU KHÓA",
        ConnectionStatus.Connecting => "ĐANG KẾT NỐI...",
        ConnectionStatus.Connected => "ĐÃ KẾT NỐI",
        ConnectionStatus.Expired => "HẾT HẠN / TỪ CHỐI",
        ConnectionStatus.PermissionRequired => "CẦN CẤP QUYỀN",
        ConnectionStatus.ManualOnly => "MANUAL ONLY",
        ConnectionStatus.Blocked => "BỊ CHẶN",
        ConnectionStatus.Error => "LỖI KẾT NỐI",
        _ => status.ToString()
    };

    public static string MapSeverity(ConnectionStatus status) => status switch
    {
        ConnectionStatus.Connected => "Success",
        ConnectionStatus.Configured or ConnectionStatus.ManualOnly or ConnectionStatus.NotConfigured => "Warning",
        ConnectionStatus.Connecting => "Info",
        _ => "Error"
    };
}

public sealed class AccountsViewModel : PageViewModelBase
{
    private readonly AccountManagerService accountManager;
    private readonly IShellFeedbackService feedback;
    private CancellationTokenSource? activeOperationCts;

    private PlatformType selectedPlatform = PlatformType.Gemini;
    private bool isBusy;
    private string busyMessage = "";
    private string? panelSuccessMessage;
    private string? panelErrorMessage;

    // Gemini state
    private ConnectionStatus geminiStatus = ConnectionStatus.NotConfigured;
    private bool geminiHasKey;
    private string geminiSelectedModel = AccountManagerService.DefaultPreferredGeminiModel;
    private string geminiDailyCallLimitText = "20";
    private string geminiDailyTokenLimitText = "50000";
    private bool geminiFreeTierConfirmed;
    private string geminiUsageSummary = "Ngày PT: 0 HTTP · 0 lượt tạo · 0 token · 0 cache hit";
    private string geminiLastVerifiedText = "Chưa xác minh kết nối";

    // Muasam.pro state
    private bool muasamManualEnabled = true;
    private string muasamNotes = "";
    private string muasamEligibilityText = "";
    private string muasamAutomationText = "";

    // Threads state
    private ConnectionStatus threadsStatus = ConnectionStatus.PermissionRequired;
    private string threadsAppId = "";
    private string threadsRedirectUri = "";
    private string threadsAuthorizationUrl = "";
    private string threadsAccountSummary = "Chưa kết nối tài khoản Threads";
    private string threadsLastVerifiedText = "Chưa xác minh kết nối";
    private ThreadsAuthorizationSession? activeThreadsSession;
    private readonly ILocalOAuthCallbackService callbacks;
    public const string LocalRedirect = "https://threads-sample.meta:8000/callback";
    private static readonly Uri CallbackUri = new(LocalRedirect);
    private LocalOAuthReadiness? readiness;
    public bool CanStart => !IsBusy;
    public RelayCommand CheckLocalCommand { get; }
    public string LocalChecks => readiness is not { } r ? "Chưa kiểm tra môi trường" :
        $"Hosts {(r.Hosts ? "✓" : "×")}    Cổng 8000 {(r.Port ? "✓" : "×")}    HTTPS {(r.Certificate ? "✓" : "×")}    mkcert {(r.Mkcert ? "✓" : "×")}";
    public string LocalHint => readiness?.Guidance ?? "Bấm Kiểm tra máy trước khi kết nối.";
    public bool LocalReady => readiness?.Ready == true;

    private void InspectLocal()
    {
        try { readiness = callbacks.Inspect(IsFacebookSelected ? new Uri(FacebookPolicy.Redirect) : CallbackUri); }
        catch { readiness = new(false, false, false, false, "Không đọc được cấu hình. Xem docs/THREADS-SETUP.md."); }
        OnPropertyChanged(nameof(LocalChecks));
        OnPropertyChanged(nameof(LocalHint));
        OnPropertyChanged(nameof(LocalReady));
    }

    // Facebook state
    private ConnectionStatus facebookStatus = ConnectionStatus.PermissionRequired;
    private string facebookAccountSummary = "Chưa chọn Facebook Page quản lý";
    private string facebookLastVerifiedText = "Chưa xác minh kết nối";
    private string facebookTokenMinutesText = "60";
    private DiscoveredFacebookPage? selectedFacebookPage;
    private string facebookPermissionsSummary = "Cần pages_show_list, pages_read_engagement và pages_manage_posts.";
    private DateTimeOffset? pageUntil;
    private string fbAppId = "";
    private System.Windows.Media.Imaging.BitmapImage? avatar;
    public string FacebookAppId { get => fbAppId; set => SetProperty(ref fbAppId, value); }
    public string FacebookConfig { get; set; } = "";
    public string FacebookRedirect => FacebookPolicy.Redirect;
    public System.Windows.Media.Imaging.BitmapImage? Avatar { get => avatar; private set => SetProperty(ref avatar, value); }
    private async Task LoadAvatarAsync(CancellationToken ct)
    {
        Avatar = null;
        try
        {
            if (await accountManager.FacebookPictureAsync(ct) is not { } bytes) return;
            using var stream = new System.IO.MemoryStream(bytes);
            var image = new System.Windows.Media.Imaging.BitmapImage();
            image.BeginInit();
            image.CacheOption = System.Windows.Media.Imaging.BitmapCacheOption.OnLoad;
            image.DecodePixelWidth = 72;
            image.StreamSource = stream;
            image.EndInit();
            image.Freeze();
            Avatar = image;
        }
        catch { /* A missing avatar must not invalidate an authenticated Page. */ }
    }

    public AccountsViewModel(AccountManagerService accountManager, IShellFeedbackService feedback, ILocalOAuthCallbackService callbacks)
        : base(NavigationService.AllDestinations.First(d => d.Section == NavigationSection.Accounts))
    {
        this.callbacks = callbacks;
        CheckLocalCommand = new RelayCommand(InspectLocal, () => !IsBusy);
        this.accountManager = accountManager;
        this.feedback = feedback;

        ProviderCards = [];
        GeminiModels = [];
        DiscoveredFacebookPages = [];

        CancelOperationCommand = new RelayCommand(CancelActiveOperation, () => IsBusy);
        TestGeminiConnectionCommand = new AsyncRelayCommand(TestGeminiConnectionAsync, () => !IsBusy && GeminiHasKey);
        SaveGeminiSettingsCommand = new AsyncRelayCommand(SaveGeminiSettingsAsync, () => !IsBusy);
        RequestRemoveGeminiKeyCommand = new RelayCommand(RequestRemoveGeminiKey, () => !IsBusy && GeminiHasKey);

        OpenMuasamWebsiteCommand = new RelayCommand(OpenMuasamWebsite);
        SaveMuasamSettingsCommand = new AsyncRelayCommand(SaveMuasamSettingsAsync, () => !IsBusy);

        BeginThreadsOAuthCommand = new AsyncRelayCommand(BeginThreadsOAuthAsync, () => !IsBusy);
        OpenThreadsAuthUrlCommand = new RelayCommand(OpenThreadsAuthUrl, () => !string.IsNullOrWhiteSpace(ThreadsAuthorizationUrl));
        VerifyThreadsCommand = new AsyncRelayCommand(VerifyThreadsAsync, () => !IsBusy);
        RequestDisconnectThreadsCommand = new RelayCommand(RequestDisconnectThreads, () => !IsBusy);

        ConnectFacebookPageCommand = new AsyncRelayCommand(ConnectFacebookPageAsync, () => !IsBusy && SelectedFacebookPage?.CanCreateContent == true);
        VerifyFacebookCommand = new AsyncRelayCommand(VerifyFacebookAsync, () => !IsBusy);
        RequestDisconnectFacebookCommand = new RelayCommand(RequestDisconnectFacebook, () => !IsBusy);
    }

    public ObservableCollection<ProviderCardViewModel> ProviderCards { get; }
    public ObservableCollection<string> GeminiModels { get; }
    public ObservableCollection<DiscoveredFacebookPage> DiscoveredFacebookPages { get; }

    public RelayCommand CancelOperationCommand { get; }
    public AsyncRelayCommand TestGeminiConnectionCommand { get; }
    public AsyncRelayCommand SaveGeminiSettingsCommand { get; }
    public RelayCommand RequestRemoveGeminiKeyCommand { get; }

    public RelayCommand OpenMuasamWebsiteCommand { get; }
    public AsyncRelayCommand SaveMuasamSettingsCommand { get; }

    public AsyncRelayCommand BeginThreadsOAuthCommand { get; }
    public RelayCommand OpenThreadsAuthUrlCommand { get; }
    public AsyncRelayCommand VerifyThreadsCommand { get; }
    public RelayCommand RequestDisconnectThreadsCommand { get; }

    public AsyncRelayCommand ConnectFacebookPageCommand { get; }
    public AsyncRelayCommand VerifyFacebookCommand { get; }
    public RelayCommand RequestDisconnectFacebookCommand { get; }

    public PlatformType SelectedPlatform
    {
        get => selectedPlatform;
        set
        {
            if (IsBusy) return;
            if (SetProperty(ref selectedPlatform, value))
            {
                ClearPanelMessages();
                SyncSelectedCard();
                OnPropertyChanged(nameof(IsGeminiSelected));
                OnPropertyChanged(nameof(IsMuasamSelected));
                OnPropertyChanged(nameof(IsThreadsSelected));
                if (IsThreadsSelected || IsFacebookSelected) InspectLocal();
                OnPropertyChanged(nameof(IsFacebookSelected));
            }
        }
    }

    public bool IsGeminiSelected => SelectedPlatform == PlatformType.Gemini;
    public bool IsMuasamSelected => SelectedPlatform == PlatformType.MuasamPro;
    public bool IsThreadsSelected => SelectedPlatform == PlatformType.Threads;
    public bool IsFacebookSelected => SelectedPlatform == PlatformType.Facebook;

    public bool IsBusy
    {
        get => isBusy;
        private set
        {
            if (SetProperty(ref isBusy, value))
            {
                OnPropertyChanged(nameof(CanStart));
                CheckLocalCommand.NotifyCanExecuteChanged();
                RefreshCommandStates();
            }
        }
    }

    public string BusyMessage { get => busyMessage; private set => SetProperty(ref busyMessage, value); }

    public string? PanelSuccessMessage
    {
        get => panelSuccessMessage;
        private set
        {
            if (SetProperty(ref panelSuccessMessage, value))
                OnPropertyChanged(nameof(HasPanelSuccess));
        }
    }

    public string? PanelErrorMessage
    {
        get => panelErrorMessage;
        private set
        {
            if (SetProperty(ref panelErrorMessage, value))
                OnPropertyChanged(nameof(HasPanelError));
        }
    }

    public bool HasPanelSuccess => !string.IsNullOrWhiteSpace(PanelSuccessMessage);
    public bool HasPanelError => !string.IsNullOrWhiteSpace(PanelErrorMessage);

    // Gemini properties
    public ConnectionStatus GeminiStatus
    {
        get => geminiStatus;
        private set
        {
            if (SetProperty(ref geminiStatus, value))
            {
                OnPropertyChanged(nameof(GeminiStatusLabel));
                OnPropertyChanged(nameof(GeminiStatusSeverity));
            }
        }
    }

    public string GeminiStatusLabel => ProviderCardViewModel.FormatStatus(GeminiStatus);
    public string GeminiStatusSeverity => ProviderCardViewModel.MapSeverity(GeminiStatus);

    public bool GeminiHasKey
    {
        get => geminiHasKey;
        private set
        {
            if (SetProperty(ref geminiHasKey, value))
            {
                OnPropertyChanged(nameof(GeminiKeyActionLabel));
                OnPropertyChanged(nameof(GeminiKeyStoredText));
                RefreshCommandStates();
            }
        }
    }

    public string GeminiKeyActionLabel => GeminiHasKey ? "Thay khóa API" : "Lưu khóa API";
    public string GeminiKeyStoredText => GeminiHasKey
        ? "Khóa hiện tại đang được mã hóa DPAPI CurrentUser (không hiển thị dạng rõ)."
        : "Chưa lưu khóa sản phẩm. Không tự động di chuyển khóa cũ từ T00.";

    public string GeminiSelectedModel { get => geminiSelectedModel; set => SetProperty(ref geminiSelectedModel, value); }
    public string GeminiDailyCallLimitText { get => geminiDailyCallLimitText; set => SetProperty(ref geminiDailyCallLimitText, value); }
    public string GeminiDailyTokenLimitText { get => geminiDailyTokenLimitText; set => SetProperty(ref geminiDailyTokenLimitText, value); }
    public bool GeminiFreeTierConfirmed { get => geminiFreeTierConfirmed; set => SetProperty(ref geminiFreeTierConfirmed, value); }
    public string GeminiUsageSummary { get => geminiUsageSummary; private set => SetProperty(ref geminiUsageSummary, value); }
    public string GeminiLastVerifiedText { get => geminiLastVerifiedText; private set => SetProperty(ref geminiLastVerifiedText, value); }

    // Muasam.pro properties
    public string MuasamProviderUrl => AccountManagerService.MuasamProUrl;
    public bool MuasamManualEnabled { get => muasamManualEnabled; set => SetProperty(ref muasamManualEnabled, value); }
    public string MuasamNotes { get => muasamNotes; set => SetProperty(ref muasamNotes, value); }
    public string MuasamEligibilityText { get => muasamEligibilityText; private set => SetProperty(ref muasamEligibilityText, value); }
    public string MuasamAutomationText { get => muasamAutomationText; private set => SetProperty(ref muasamAutomationText, value); }

    // Threads properties
    public ConnectionStatus ThreadsStatus
    {
        get => threadsStatus;
        private set
        {
            if (SetProperty(ref threadsStatus, value))
            {
                OnPropertyChanged(nameof(ThreadsStatusLabel));
                OnPropertyChanged(nameof(ThreadsStatusSeverity));
            }
        }
    }

    public string ThreadsPermission => accountManager.ThreadsPermissionLabel;
    public string ThreadsStatusLabel => ProviderCardViewModel.FormatStatus(ThreadsStatus);
    public string ThreadsStatusSeverity => ProviderCardViewModel.MapSeverity(ThreadsStatus);
    public string ThreadsAppId { get => threadsAppId; set => SetProperty(ref threadsAppId, value); }
    public string ThreadsRedirectUri { get => threadsRedirectUri; set => SetProperty(ref threadsRedirectUri, value); }

    public string ThreadsAuthorizationUrl
    {
        get => threadsAuthorizationUrl;
        private set
        {
            if (SetProperty(ref threadsAuthorizationUrl, value))
            {
                OnPropertyChanged(nameof(HasThreadsAuthUrl));
                OpenThreadsAuthUrlCommand.NotifyCanExecuteChanged();
            }
        }
    }

    public bool HasThreadsAuthUrl => !string.IsNullOrWhiteSpace(ThreadsAuthorizationUrl);
    public string ThreadsAccountSummary { get => threadsAccountSummary; private set => SetProperty(ref threadsAccountSummary, value); }
    public string ThreadsLastVerifiedText { get => threadsLastVerifiedText; private set => SetProperty(ref threadsLastVerifiedText, value); }

    // Facebook properties
    public ConnectionStatus FacebookStatus
    {
        get => facebookStatus;
        private set
        {
            if (SetProperty(ref facebookStatus, value))
            {
                OnPropertyChanged(nameof(FacebookStatusLabel));
                OnPropertyChanged(nameof(FacebookStatusSeverity));
            }
        }
    }

    public string FacebookStatusLabel => ProviderCardViewModel.FormatStatus(FacebookStatus);
    public string FacebookStatusSeverity => ProviderCardViewModel.MapSeverity(FacebookStatus);
    public string FacebookAccountSummary { get => facebookAccountSummary; private set => SetProperty(ref facebookAccountSummary, value); }
    public string FacebookLastVerifiedText { get => facebookLastVerifiedText; private set => SetProperty(ref facebookLastVerifiedText, value); }
    public string FacebookTokenMinutesText { get => facebookTokenMinutesText; set => SetProperty(ref facebookTokenMinutesText, value); }
    public string FacebookPermissionsSummary { get => facebookPermissionsSummary; private set => SetProperty(ref facebookPermissionsSummary, value); }

    public DiscoveredFacebookPage? SelectedFacebookPage
    {
        get => selectedFacebookPage;
        set
        {
            if (SetProperty(ref selectedFacebookPage, value))
                ConnectFacebookPageCommand.NotifyCanExecuteChanged();
        }
    }

    public async Task SaveGeminiApiKeyFromBoxAsync(string apiKey)
    {
        ClearPanelMessages();
        try
        {
            await accountManager.SaveGeminiApiKeyAsync(apiKey);
            await RefreshAsync();
            PanelSuccessMessage = "Đã lưu khóa Gemini mã hóa DPAPI CurrentUser (trạng thái Configured). Nhấn 'Kiểm tra kết nối & Tải model' để xác minh.";
            feedback.ShowToast("Đã lưu khóa Gemini", "Khóa đã được mã hóa an toàn bằng Windows DPAPI CurrentUser.", "Success");
        }
        catch (Exception ex)
        {
            PanelErrorMessage = ex.Message;
        }
    }

    public async Task ConnectThreadsAsync(string secret)
    {
        if (IsBusy) return;
        ClearPanelMessages();
        InspectLocal();
        if (ThreadsRedirectUri != LocalRedirect)
        {
            PanelErrorMessage = $"Để nhận tự động, đăng ký và nhập chính xác {LocalRedirect}.";
            return;
        }
        if (!LocalReady) { PanelErrorMessage = LocalHint; return; }
        if (string.IsNullOrWhiteSpace(secret) || !ThreadsAppId.All(char.IsAsciiDigit) || ThreadsAppId.Length == 0)
        {
            PanelErrorMessage = "Nhập Threads App ID dạng số và Threads App Secret của cùng ứng dụng.";
            return;
        }
        if (activeThreadsSession != null) accountManager.CancelThreadsOAuth(activeThreadsSession);
        activeThreadsSession = null;
        ThreadsAuthorizationUrl = "";
        await RunCancellableAsync("Đang chuẩn bị HTTPS…", async ct =>
        {
            var session = await accountManager.BeginThreadsOAuthAsync(ThreadsAppId, LocalRedirect, ct);
            try
            {
                var result = await callbacks.ReceiveAsync(new(CallbackUri, session.State, session.ExpiresUtc), () =>
                {
                    BusyMessage = "Đang chờ bạn cấp quyền trong trình duyệt · tối đa 10 phút";
                    try { Process.Start(new ProcessStartInfo(session.AuthorizationUrl) { UseShellExecute = true }); }
                    catch { throw new LocalOAuthException("Không mở được trình duyệt. Kiểm tra trình duyệt mặc định."); }
                }, ct);
                ct.ThrowIfCancellationRequested();
                if (result.Denied || result.Callback == null)
                    throw new LocalOAuthException("Đã từ chối hoặc Meta không cấp quyền. Kiểm tra vai trò Threads Tester rồi kết nối lại.");
                await FinishThreadsAsync(session, result.Callback, secret, ct);
            }
            finally
            {
                accountManager.CancelThreadsOAuth(session);
                InspectLocal();
            }
        });
    }

    private async Task FinishThreadsAsync(ThreadsAuthorizationSession session, string callback, string secret, CancellationToken ct)
    {
        BusyMessage = "Đang đổi mã và xác minh danh tính…";
        try
        {
            var target = await accountManager.CompleteThreadsOAuthAsync(session, callback, secret, ct);
            BusyMessage = "Đã xác minh danh tính. Đang kiểm tra quyền đăng…";
            var (_, quota) = await accountManager.CheckPublishingAsync(target.Id, ct);
            PanelSuccessMessage = $"Đã kết nối @{target.Name}. {quota.Label}";
        }
        finally { await RefreshAsync(); }
    }

    public async Task CompleteThreadsOAuthFromBoxesAsync(string callbackUrl, string appSecret)
    {
        ClearPanelMessages();
        if (activeThreadsSession == null)
        {
            PanelErrorMessage = "Hãy tạo URL OAuth Threads trước khi hoàn tất kết nối.";
            return;
        }

        await RunCancellableAsync("Đang đổi mã OAuth và xác minh tài khoản Threads...", async ct =>
        {
            var session = activeThreadsSession;
            activeThreadsSession = null;
            ThreadsAuthorizationUrl = "";
            await FinishThreadsAsync(session, callbackUrl, appSecret, ct);
        });
    }

    public Task ConnectFacebookAsync(string secret) =>
        RunCancellableAsync("Đang chờ đăng nhập Facebook và kiểm tra quyền…", async ct =>
        {
            ResetFacebookSelection();
            InspectLocal();
            if (!LocalReady) throw new LocalOAuthException(LocalHint);
            FacebookLoginResult session;
            try
            {
                session = await accountManager.FacebookLoginAsync(FacebookAppId.Trim(), FacebookConfig.Trim(), secret, callbacks,
                    url => Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }), ct);
            }
            finally { InspectLocal(); }
            await DiscoverAsync(session.Token, session.User.Name, session.Until, ct);
        });

    public Task DiscoverFacebookPagesFromBoxAsync(string userToken) =>
        RunCancellableAsync("Đang kiểm tra danh sách Trang…", async ct =>
        {
            ResetFacebookSelection();
            if (!int.TryParse(FacebookTokenMinutesText, out var minutes) || minutes is < 1 or > 60)
                throw new LocalOAuthException("Nhập số phút còn lại từ 1 đến 60.");
            await DiscoverAsync(userToken, "Phiên thủ công", DateTimeOffset.UtcNow.AddMinutes(minutes), ct);
        });

    private void ResetFacebookSelection()
    {
        SelectedFacebookPage = null;
        DiscoveredFacebookPages.Clear();
        FacebookPermissionsSummary = "Chưa kiểm tra quyền.";
        pageUntil = null;
    }

    private async Task DiscoverAsync(string token, string user, DateTimeOffset until, CancellationToken ct)
    {
        var discovery = await accountManager.DiscoverFacebookPagesAsync(token, ct);
        var missing = FacebookPolicy.Scope.Split(',').Where(p =>
            !discovery.Permissions.Any(g => g.Permission == p && g.Status == "granted")).ToArray();
        FacebookPermissionsSummary = missing.Length == 0
            ? $"{user}   ·   Đã cấp đủ 3 quyền   ·   {FacebookPolicy.Scope.Replace(",", ", ")}"
            : "Thiếu quyền " + string.Join(", ", missing);
        if (missing.Length > 0) throw new MetaException(MetaIssue.Denied);
        pageUntil = until;
        foreach (var page in discovery.Pages) DiscoveredFacebookPages.Add(page);
        if (!DiscoveredFacebookPages.Any(x => x.CanCreateContent))
            PanelErrorMessage = "Chưa có Trang đủ quyền. Kiểm tra quyền tạo nội dung hoặc tạo Trang trong Facebook.";
        else PanelSuccessMessage = $"Đã xác minh {user}. Chọn một trong {discovery.Pages.Count} Trang và bấm Lưu Trang.";
    }

    protected override async Task LoadCoreAsync(CancellationToken ct)
    {
        var accounts = await accountManager.GetAllAccountsAsync(ct);
        ProviderCards.Clear();
        foreach (var acc in accounts)
            ProviderCards.Add(new ProviderCardViewModel(acc, p => SelectedPlatform = p));
        SyncSelectedCard();

        // Gemini
        var gemini = await accountManager.GetGeminiSnapshotAsync(ct);
        GeminiStatus = gemini.Status;
        GeminiHasKey = gemini.HasApiKey;
        GeminiDailyCallLimitText = gemini.DailyCallLimit.ToString();
        GeminiDailyTokenLimitText = gemini.DailyTokenLimit.ToString();
        GeminiFreeTierConfirmed = gemini.FreeTierConfirmed;
        GeminiLastVerifiedText = gemini.LastVerifiedUtc is { } gdt
            ? $"Xác minh gần nhất: {gdt:yyyy-MM-dd HH:mm:ss} UTC"
            : "Chưa xác minh kết nối trực tuyến";
        GeminiUsageSummary =
            $"Ngày PT ({gemini.TodayUsage.Date}): HTTP {gemini.TodayUsage.Requests} · Tạo {gemini.TodayUsage.Generations}/{gemini.DailyCallLimit} · Cache hit {gemini.TodayUsage.Hits} · Token {gemini.TodayUsage.Total:N0}/{gemini.DailyTokenLimit:N0} (dự phòng {gemini.TodayUsage.Reserved:N0})";

        GeminiModels.Clear();
        foreach (var model in gemini.AvailableModels)
            GeminiModels.Add(model);
        if (!GeminiModels.Contains(gemini.SelectedModel, StringComparer.Ordinal))
            GeminiModels.Add(gemini.SelectedModel);
        GeminiSelectedModel = gemini.SelectedModel;

        // Muasam.pro
        var muasam = await accountManager.GetMuasamProSnapshotAsync(ct);
        MuasamManualEnabled = muasam.ManualWorkflowEnabled;
        MuasamNotes = muasam.Notes;
        MuasamEligibilityText = muasam.PublicAffiliateEligibility;
        MuasamAutomationText = muasam.AutomationAuthorization;

        // Threads
        var threadsOverview = accounts.First(a => a.Platform == PlatformType.Threads);
        var (appId, redirectUri) = await accountManager.GetThreadsAppConfigAsync(ct);
        ThreadsStatus = threadsOverview.Status;
        OnPropertyChanged(nameof(ThreadsPermission));
        ThreadsAppId = appId;
        ThreadsRedirectUri = string.IsNullOrWhiteSpace(redirectUri) ? LocalRedirect : redirectUri;
        ThreadsAccountSummary = threadsOverview.SelectedTarget;
        ThreadsLastVerifiedText = threadsOverview.LastVerifiedUtc is { } tdt
            ? $"Xác minh gần nhất: {tdt:yyyy-MM-dd HH:mm:ss} UTC"
            : "Chưa xác minh kết nối trực tuyến";

        // Facebook
        var fbOverview = accounts.First(a => a.Platform == PlatformType.Facebook);
        FacebookStatus = fbOverview.Status;
        if (FacebookAppId == "") FacebookAppId = await accountManager.FacebookAppIdAsync(ct) ?? "";
        if (FacebookStatus == ConnectionStatus.Connected && pageUntil == null)
            FacebookPermissionsSummary = "Đã kiểm tra khi chọn Trang   ·   CREATE_CONTENT   ·   " + FacebookPolicy.Scope.Replace(",", ", ");
        FacebookAccountSummary = fbOverview.SelectedTarget;
        FacebookLastVerifiedText = fbOverview.LastVerifiedUtc is { } fdt
            ? $"Xác minh {fdt.LocalDateTime:dd/MM HH:mm}   ·   Hạn phiên cục bộ {fbOverview.TokenExpiresUtc?.LocalDateTime:dd/MM HH:mm}"
            : "Chưa xác minh kết nối trực tuyến";
    }

    private async Task TestGeminiConnectionAsync()
    {
        ClearPanelMessages();
        await RunCancellableAsync("Đang kiểm tra kết nối Gemini và tải danh sách model động...", async ct =>
        {
            var result = await accountManager.TestGeminiConnectionAsync(ct);
            await RefreshAsync();
            if (result.Success)
            {
                PanelSuccessMessage = result.Message;
                feedback.ShowToast("Kết nối Gemini thành công", $"Đã tải {result.AvailableModels.Count} model. Đề xuất: {result.RecommendedModel}.", "Success");
            }
            else
            {
                PanelErrorMessage = result.Message;
                feedback.ShowToast("Kiểm tra Gemini chưa thành công", result.Message, "Error");
            }
        });
    }

    private async Task SaveGeminiSettingsAsync()
    {
        ClearPanelMessages();
        if (!int.TryParse(GeminiDailyCallLimitText, out var calls) || !long.TryParse(GeminiDailyTokenLimitText, out var tokens))
        {
            PanelErrorMessage = "Giới hạn lượt tạo và giới hạn token/ngày phải là số nguyên dương.";
            return;
        }

        try
        {
            await accountManager.SaveGeminiSettingsAsync(GeminiSelectedModel, calls, tokens, GeminiFreeTierConfirmed);
            await RefreshAsync();
            PanelSuccessMessage = "Đã lưu cấu hình model và giới hạn ngày cho Gemini vào SQLite (không bật thanh toán).";
            feedback.ShowToast("Đã lưu cấu hình Gemini", $"Model {GeminiSelectedModel} · {calls} lượt / {tokens:N0} token/ngày.", "Success");
        }
        catch (Exception ex)
        {
            PanelErrorMessage = ex.Message;
        }
    }

    private void RequestRemoveGeminiKey()
    {
        feedback.ShowConfirmation(
            "Xác nhận xóa khóa Gemini cục bộ",
            "Thao tác này sẽ xóa khóa API Gemini khỏi kho Windows DPAPI trên máy và đặt trạng thái về Chưa cấu hình. Hãy thu hồi khóa cũ thủ công trên Google AI Studio nếu cần.",
            "Xóa khóa",
            async () =>
            {
                await accountManager.RemoveGeminiApiKeyAsync();
                await RefreshAsync();
                PanelSuccessMessage = "Đã xóa khóa Gemini khỏi kho DPAPI cục bộ.";
                feedback.ShowToast("Đã xóa khóa Gemini", "Kho thông tin xác thực cục bộ đã được dọn sạch.", "Warning");
            },
            isDestructive: true);
    }

    private void OpenMuasamWebsite()
    {
        try
        {
            Process.Start(new ProcessStartInfo(AccountManagerService.MuasamProUrl) { UseShellExecute = true });
        }
        catch
        {
            PanelErrorMessage = "Không thể mở trình duyệt mặc định. Vui lòng truy cập thủ công https://vyto.muasam.pro.";
        }
    }

    private async Task SaveMuasamSettingsAsync()
    {
        ClearPanelMessages();
        await accountManager.SaveMuasamProConfigurationAsync(MuasamManualEnabled, MuasamNotes);
        await RefreshAsync();
        PanelSuccessMessage = "Đã lưu cấu hình quy trình nhập tay Muasam.pro (trạng thái giữ nguyên ManualOnly).";
        feedback.ShowToast("Đã lưu cấu hình Muasam.pro", "Trạng thái vẫn là ManualOnly cho đến khi có cấp phép chính thức.", "Info");
    }

    private async Task BeginThreadsOAuthAsync()
    {
        ClearPanelMessages();
        activeThreadsSession = null;
        ThreadsAuthorizationUrl = "";
        try
        {
            if (Uri.TryCreate(ThreadsRedirectUri, UriKind.Absolute, out var redirect) &&
                redirect.Host.TrimEnd('.') == CallbackUri.Host)
            {
                InspectLocal();
                if (ThreadsRedirectUri != LocalRedirect || readiness is not { Hosts: true, Certificate: true })
                {
                    PanelErrorMessage = "Kiểm tra ánh xạ hosts, chứng chỉ và URI cục bộ trước khi mở trình duyệt.";
                    return;
                }
            }
            activeThreadsSession = await accountManager.BeginThreadsOAuthAsync(ThreadsAppId, ThreadsRedirectUri);
            ThreadsAuthorizationUrl = activeThreadsSession.AuthorizationUrl;
            PanelSuccessMessage = "Đã tạo URL OAuth Threads kèm state một lần (hiệu lực 10 phút). Mở trình duyệt để đăng nhập thủ công rồi dán URL callback và App Secret vào ô ẩn bên dưới.";
        }
        catch (Exception ex)
        {
            PanelErrorMessage = ex is MetaException
                ? "Threads App ID (chỉ số) hoặc Redirect URI (HTTPS không chứa query/fragment) không hợp lệ."
                : "Không tạo được phiên OAuth. Kiểm tra cấu hình và thử lại.";
        }
    }

    private void OpenThreadsAuthUrl()
    {
        if (string.IsNullOrWhiteSpace(ThreadsAuthorizationUrl)) return;
        try
        {
            Process.Start(new ProcessStartInfo(ThreadsAuthorizationUrl) { UseShellExecute = true });
        }
        catch
        {
            PanelErrorMessage = "Kiểm tra trình duyệt mặc định rồi chọn Mở trình duyệt lần nữa.";
        }
    }

    public Task RefreshThreadsAsync(string token) => RunCancellableAsync("Đang làm mới phiên Threads…", async ct =>
    {
        await accountManager.RefreshThreadsAsync(token, ct);
        await RefreshAsync();
        PanelSuccessMessage = "Đã làm mới phiên và xác minh danh tính. Hãy kiểm tra lại quyền đăng.";
    });

    private async Task VerifyThreadsAsync()
    {
        ClearPanelMessages();
        await RunCancellableAsync("Đang kiểm tra kết nối tài khoản Threads...", async ct =>
        {
            var overview = await accountManager.VerifyThreadsConnectionAsync(ct);
            await RefreshAsync();
            if (overview.Status == ConnectionStatus.Connected)
            {
                var (_, quota) = await accountManager.CheckPublishingAsync(overview.ExternalAccountId!, ct);
                PanelSuccessMessage = $"Đã xác minh {overview.SelectedTarget} · {quota.Label}";
            }
            else
                PanelErrorMessage = overview.LastErrorMessage ?? "Chưa xác minh được kết nối Threads.";
        });
    }

    private void RequestDisconnectThreads()
    {
        feedback.ShowConfirmation(
            "Xác nhận ngắt kết nối Threads",
            "Thao tác này sẽ xóa token Threads khỏi kho DPAPI cục bộ và đặt trạng thái về Cần cấp quyền.",
            "Ngắt kết nối",
            async () =>
            {
                activeThreadsSession = null;
                ThreadsAuthorizationUrl = "";
                var result = await accountManager.DisconnectThreadsAsync();
                await RefreshAsync();
                PanelSuccessMessage = result.Message;
                feedback.ShowToast("Đã ngắt kết nối Threads", result.Message, "Warning");
            },
            isDestructive: true);
    }

    private async Task ConnectFacebookPageAsync()
    {
        ClearPanelMessages();
        if (SelectedFacebookPage == null || pageUntil == null) return;
        var minutes = int.TryParse(FacebookTokenMinutesText, out var parsed) ? parsed : 60;

        await RunCancellableAsync("Đang xác minh quyền Page và lưu Page Access Token...", async ct =>
        {
            var target = await accountManager.ConnectFacebookPageAsync(SelectedFacebookPage, minutes, ct, pageUntil);
            SelectedFacebookPage = null;
            DiscoveredFacebookPages.Clear();
            await LoadAvatarAsync(ct);
            await RefreshAsync();
            PanelSuccessMessage = $"Đã kết nối Facebook Page '{target.Name}' (ID {target.Id}) và lưu phiên bằng DPAPI.";
        });
    }

    private async Task VerifyFacebookAsync()
    {
        ClearPanelMessages();
        await RunCancellableAsync("Đang kiểm tra kết nối Facebook Page...", async ct =>
        {
            var overview = await accountManager.VerifyFacebookConnectionAsync(ct);
            if (overview.Status == ConnectionStatus.Connected) await LoadAvatarAsync(ct);
            await RefreshAsync();
            if (overview.Status == ConnectionStatus.Connected)
                PanelSuccessMessage = $"Kết nối Facebook Page hợp lệ: {overview.SelectedTarget}.";
            else
                PanelErrorMessage = overview.LastErrorMessage ?? "Chưa xác minh được kết nối Facebook Page.";
        });
    }

    private void RequestDisconnectFacebook()
    {
        feedback.ShowConfirmation(
            "Xác nhận ngắt kết nối Facebook Page",
            "Thao tác này sẽ thử thu hồi quyền phía Meta (nếu token còn hạn) và xóa Page Access Token khỏi kho DPAPI cục bộ.",
            "Ngắt kết nối",
            async () =>
            {
                var result = await accountManager.DisconnectFacebookAsync();
                ResetFacebookSelection();
                Avatar = null;
                await RefreshAsync();
                PanelSuccessMessage = result.Message;
                feedback.ShowToast("Đã ngắt kết nối Facebook Page", result.Message, "Warning");
            },
            isDestructive: true);
    }

    private async Task RunCancellableAsync(string message, Func<CancellationToken, Task> action)
    {
        if (IsBusy) return;
        ClearPanelMessages();
        activeOperationCts?.Dispose();
        activeOperationCts = new CancellationTokenSource();
        BusyMessage = message;
        IsBusy = true;
        try
        {
            await action(activeOperationCts.Token);
        }
        catch (OperationCanceledException)
        {
            if (IsFacebookSelected && !activeOperationCts.IsCancellationRequested) { PanelErrorMessage = "Hết thời gian chờ. Kết nối lại Facebook."; return; }
            if (IsThreadsSelected && !activeOperationCts.IsCancellationRequested)
            {
                PanelErrorMessage = "Hết thời gian chờ Threads. Hãy kiểm tra lại kết nối.";
                return;
            }
            if (IsThreadsSelected) { PanelErrorMessage = "Đã hủy thao tác. Kiểm tra trạng thái tài khoản trước khi kết nối lại."; return; }
            PanelErrorMessage = "Thao tác đã được hủy an toàn theo yêu cầu người vận hành.";
            feedback.ShowToast("Đã hủy thao tác", "Yêu cầu mạng đã bị hủy bằng CancellationToken.", "Warning");
        }
        catch (Exception ex)
        {
            PanelErrorMessage = IsThreadsSelected ? AccountManagerService.ThreadsFailure(ex) : IsFacebookSelected ? FacebookPolicy.Error(ex) : "Không hoàn tất thao tác. Kiểm tra lại cấu hình.";
        }
        finally
        {
            IsBusy = false;
            BusyMessage = "";
            activeOperationCts.Dispose();
            activeOperationCts = null;
        }
    }

    private void CancelActiveOperation() => activeOperationCts?.Cancel();

    private void ClearPanelMessages()
    {
        PanelSuccessMessage = null;
        PanelErrorMessage = null;
    }

    private void SyncSelectedCard()
    {
        foreach (var card in ProviderCards)
            card.IsSelected = card.Platform == SelectedPlatform;
    }

    private void RefreshCommandStates()
    {
        CancelOperationCommand.NotifyCanExecuteChanged();
        TestGeminiConnectionCommand.NotifyCanExecuteChanged();
        SaveGeminiSettingsCommand.NotifyCanExecuteChanged();
        RequestRemoveGeminiKeyCommand.NotifyCanExecuteChanged();
        SaveMuasamSettingsCommand.NotifyCanExecuteChanged();
        BeginThreadsOAuthCommand.NotifyCanExecuteChanged();
        VerifyThreadsCommand.NotifyCanExecuteChanged();
        RequestDisconnectThreadsCommand.NotifyCanExecuteChanged();
        ConnectFacebookPageCommand.NotifyCanExecuteChanged();
        VerifyFacebookCommand.NotifyCanExecuteChanged();
        RequestDisconnectFacebookCommand.NotifyCanExecuteChanged();
    }
}
