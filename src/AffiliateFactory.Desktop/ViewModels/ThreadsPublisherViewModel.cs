using System.Diagnostics;
using System.IO;
using AffiliateFactory.Application.Services;
using AffiliateFactory.Core.Contracts;
using AffiliateFactory.Core.Enums;
using AffiliateFactory.Core.Validation;
using AffiliateFactory.Desktop.Mvvm;
using AffiliateFactory.Desktop.Navigation;

namespace AffiliateFactory.Desktop.ViewModels;

public sealed class ThreadsPublisherViewModel : ObservableObject
{
    private readonly ThreadsPublishingService service;
    private readonly AccountManagerService accounts;
    private readonly IShellFeedbackService feedback;
    private ApprovedForPublishing? approved;
    private CancellationTokenSource? running;
    private string body = "";
    private AccountOverview? account;
    private ThreadsSource? source;
    private PublishingOperation? selected;
    private bool historyMode;

    public ThreadsPublisherViewModel(ThreadsPublishingService service, AccountManagerService accounts,
        IShellFeedbackService feedback, INavigationService nav)
    {
        this.service = service;
        this.accounts = accounts;
        this.feedback = feedback;
        Connect = new(() =>
        {
            nav.NavigateTo(NavigationSection.Accounts);
            ((AccountsViewModel)nav.CurrentViewModel).SelectedPlatform = PlatformType.Threads;
        });
        Reload = new(() => LoadAsync(Source?.Draft?.Id), () => Idle);
        Approve = new(() => RunAsync(async ct =>
        {
            Progress("Đang xác minh quyền và bản cuối…", true);
            approved = await service.ApproveAsync(Account!.ExternalAccountId!, Preview, ct);
            Progress("Đã duyệt bản cuối. Cần xác nhận riêng để đăng.", false);
        }), () => Idle && Connected && Valid && !Duplicate);
        Publish = new(Confirm, () => Idle && approved != null);
        Cancel = new(() => running?.Cancel());
        Toggle = new(() => { historyMode = !historyMode; Update(); }, () => Idle);
        Open = new(() =>
        {
            if (Uri.TryCreate(Selected?.Permalink, UriKind.Absolute, out var uri) && ThreadsText.SafePermalink(uri))
                try { Process.Start(new ProcessStartInfo(uri.AbsoluteUri) { UseShellExecute = true }); }
                catch { Progress("Không mở được trình duyệt.", false); }
        }, () => Selected is { Permalink: not null, Status: PublishingStatus.Published });
        Reconcile = new(() => RunAsync(async ct =>
        {
            Progress("Đang đối soát, chỉ đọc…", true);
            await ResultAsync(await service.ReconcileAsync(Selected!.Id, ct));
        }), () => Idle && Selected?.Status is PublishingStatus.OutcomeUnknown or PublishingStatus.Publishing);

        accounts.AccountsChanged += (_, _) =>
        {
            if (Idle) { approved = null; Message = ""; Update(); }
        };
    }

    public RelayCommand Connect { get; }
    public AsyncRelayCommand Reload { get; }
    public AsyncRelayCommand Approve { get; }
    public RelayCommand Publish { get; }
    public RelayCommand Cancel { get; }
    public RelayCommand Toggle { get; }
    public RelayCommand Open { get; }
    public AsyncRelayCommand Reconcile { get; }
    public IReadOnlyList<ThreadsSource> Sources { get; private set; } = [];
    public IReadOnlyList<AccountOverview> Accounts { get; private set; } = [];
    public IReadOnlyList<PublishingOperation> History { get; private set; } = [];
    public PublishingOperation? Selected { get => selected; set { if (SetProperty(ref selected, value)) Update(); } }
    public AccountOverview? Account { get => account; set { if (SetProperty(ref account, value)) Invalidate(); } }
    public ThreadsSource? Source
    {
        get => source;
        set
        {
            if (!SetProperty(ref source, value)) return;
            body = value?.Body ?? "";
            OnPropertyChanged(nameof(Body));
            Invalidate();
        }
    }
    public string Body { get => body; set { if (SetProperty(ref body, value)) Invalidate(); } }
    public ThreadsPreview Preview { get; private set; } = ThreadsText.Review(null, null, null, "");
    public bool FixedText => Source?.Draft == null;
    public bool Idle => running == null;
    public bool CanCancel { get; private set; }
    public bool ShowHistory => historyMode;
    public string ToggleLabel => historyMode ? "Soạn bài" : $"Lịch sử ({History.Count})";
    public string Message { get; private set; } = "";
    private bool Connected => Account is { Status: ConnectionStatus.Connected, ExternalAccountId: not null };
    public string Connection => Connected ? "Đã kết nối · " + accounts.ThreadsPermissionLabel :
        "Cần xác minh tài khoản và quyền đăng ở D02.";
    private bool Valid => Preview.Errors.Length == 0;
    private bool Duplicate => History.Any(i => i.Digest == Preview.Hash && i.AccountId == Account?.ExternalAccountId &&
        i.Status is PublishingStatus.Published or PublishingStatus.OutcomeUnknown or PublishingStatus.Publishing);
    public string Count => $"{Preview.Count} / 500 ký tự";
    public string Summary => (FixedText ? "Bài thử cố định · không quảng cáo" : "Chỉnh sửa cho lần đăng này · giữ nguyên D06") +
        (Preview.AiGenerated ? " · Có AI" : "");
    public string BlockReason => string.Join("\n", Preview.Errors);
    public string Checklist => string.Join("\n", Preview.Warnings.AsEnumerable()
        .Prepend(!Valid ? "Cần sửa trước khi duyệt" : FixedText ? "✓ Văn bản hợp lệ   ·   Không có URL" :
            "✓ Nội dung, công khai và liên kết D04 hợp lệ")
        .Append(Duplicate ? "Đã có lượt gửi. Xem lịch sử, không gửi lại." : approved == null ?
            "Chưa duyệt đăng · duyệt nội bộ không cấp quyền đăng." : $"✓ Đã duyệt SHA-256   {Preview.Hash[..16]}…"));
    public string HistoryDetails => Selected is not { } i ? "Chưa có biên nhận." :
        $"{i.StatusLabel}  ·  Tài khoản {i.AccountId}  ·  {i.CreatedUtc.LocalDateTime:dd/MM/yyyy HH:mm:ss}\nMã lượt  {i.Id}\n" +
        $"SHA-256  {i.Digest}\nID bài  {i.PostId ?? "Chưa xác nhận"}  {i.PublishedUtc?.LocalDateTime:dd/MM/yyyy HH:mm:ss}\n{i.Permalink}\n{i.Error}";

    private void Invalidate()
    {
        approved = null;
        Message = "";
        Preview = Source?.Review(Body) ?? ThreadsText.Review(null, null, null, "");
        Update();
    }

    public Task LoadAsync(string? draftId = null) => RunAsync(async ct =>
    {
        Accounts = (await accounts.GetAllAccountsAsync(ct)).Where(a => a.Platform == PlatformType.Threads).ToArray();
        Sources = await service.SourcesAsync(ct);
        History = await service.HistoryAsync(ct);
        OnPropertyChanged(nameof(Accounts));
        OnPropertyChanged(nameof(Sources));
        OnPropertyChanged(nameof(History));
        Account = Accounts.Single();
        Source = null;
        Source = Sources.FirstOrDefault(x => x.Draft?.Id == draftId);
        Selected = History.FirstOrDefault();
        historyMode = false;
        if (Source == null) Message = "Bản nháp này không khả dụng. Chọn bài Threads đang hoạt động.";
    });

    private void Confirm()
    {
        if (approved is not { } ticket || !Idle) return;
        feedback.ShowConfirmation("Đăng thật lên Threads?",
            $"Đích  {Account!.SelectedTarget}\n\n{ticket.Preview.FinalText}\n\nSHA-256   {Preview.Hash}\nChỉ đăng một bài. Bài có thể hiển thị ngay sau khi gửi.",
            "Xác nhận đăng", () =>
            {
                if (approved != ticket || Account?.ExternalAccountId != ticket.AccountId) return Task.CompletedTask;
                approved = null;
                return RunAsync(async ct => await ResultAsync(await service.PublishConfirmedAsync(ticket, Progress, ct)));
            });
    }

    private async Task ResultAsync(PublishingOperation item)
    {
        Accounts = (await accounts.GetAllAccountsAsync()).Where(a => a.Platform == PlatformType.Threads).ToArray();
        OnPropertyChanged(nameof(Accounts));
        Account = Accounts.Single();
        History = await service.HistoryAsync();
        OnPropertyChanged(nameof(History));
        Selected = History.First(i => i.Id == item.Id);
        Progress(item.Error ?? $"Đã xác minh bài {item.PostId}. Mở bài trong Lịch sử.", false);
    }

    private async Task RunAsync(Func<CancellationToken, Task> work)
    {
        if (!Idle) return;
        running = new();
        approved = null;
        Update();
        try { await work(running.Token); }
        catch (Exception ex)
        {
            Message = ex switch
            {
                InvalidDataException => "Nội dung đã đổi, bị chặn hoặc trùng. Tải lại và kiểm tra lịch sử.",
                InvalidOperationException => "Chưa thể thực hiện. Tải lại và chờ ít nhất một phút giữa các lần đối soát.",
                _ => AccountManagerService.ThreadsFailure(ex)
            };
        }
        finally
        {
            running.Dispose();
            running = null;
            CanCancel = false;
            Update();
        }
    }

    private void Progress(string message, bool cancel)
    {
        Message = message;
        CanCancel = cancel;
        Update();
    }

    private void Update()
    {
        foreach (var property in new[] { nameof(Preview), nameof(FixedText), nameof(Idle), nameof(CanCancel),
                 nameof(ShowHistory), nameof(ToggleLabel), nameof(Message), nameof(Connection), nameof(Count),
                 nameof(Summary), nameof(BlockReason), nameof(Checklist), nameof(HistoryDetails) })
            OnPropertyChanged(property);
        Approve.NotifyCanExecuteChanged();
        Publish.NotifyCanExecuteChanged();
        Reload.NotifyCanExecuteChanged();
        Toggle.NotifyCanExecuteChanged();
        Open.NotifyCanExecuteChanged();
        Reconcile.NotifyCanExecuteChanged();
    }
}
