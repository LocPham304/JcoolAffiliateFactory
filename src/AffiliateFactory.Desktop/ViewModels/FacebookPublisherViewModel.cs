using System.IO;
using System.Windows.Media.Imaging;
using AffiliateFactory.Application.Services;
using AffiliateFactory.Core.Contracts;
using AffiliateFactory.Core.Entities;
using AffiliateFactory.Core.Enums;
using AffiliateFactory.Core.Validation;
using AffiliateFactory.Desktop.Mvvm;
using AffiliateFactory.Desktop.Navigation;

namespace AffiliateFactory.Desktop.ViewModels;

public sealed record FacebookSource(ContentDraft? Draft)
{
    public string Label => Draft == null ? "Soạn thủ công" : Draft.BodyText.ReplaceLineEndings(" ");
}

public sealed class FacebookPublisherViewModel : ObservableObject
{
    private readonly FacebookPublishingService service;
    private readonly AccountManagerService accounts;
    private readonly IFacebookPhotoReader reader;
    private readonly IShellFeedbackService feedback;
    private FacebookApproval? approval;
    private int kind;
    private string body = FacebookPublishingService.TestText;
    private string? path;
    private string? displayedHash;
    private bool rights;
    private FacebookSource? source;
    private AffiliateLink? link;
    private PublishingOperation? selected;

    public FacebookPublisherViewModel(FacebookPublishingService service, AccountManagerService accounts,
        IFacebookPhotoReader reader, IShellFeedbackService feedback, INavigationService nav)
    {
        this.service = service;
        this.accounts = accounts;
        this.reader = reader;
        this.feedback = feedback;
        Connect = new(() =>
        {
            nav.NavigateTo(NavigationSection.Accounts);
            ((AccountsViewModel)nav.CurrentViewModel).SelectedPlatform = PlatformType.Facebook;
        });
        Toggle = new(() => { ShowHistory = !ShowHistory; Invalidate(); }, () => Idle);
        Reload = new(LoadAsync, () => Idle);
        Approve = new(() => RunAsync(async () =>
        {
            var ticket = await service.ApproveAsync(Input);
            if (ticket.Input != Input || ticket.PhotoHash != displayedHash)
                throw new InvalidDataException("Dữ liệu đã đổi. Chọn lại ảnh và duyệt lại.");
            approval = ticket;
            Message = "Đã duyệt SHA-256   " + ticket.Digest;
        }), () => Idle && Issue == null);
        Publish = new(Confirm, () => Idle && approval != null && Issue == null);
        Reconcile = new(() => RunAsync(async () => await CompleteAsync(await service.ReconcileAsync(Selected!.Id))),
            () => Idle && Selected?.Status is PublishingStatus.Publishing or PublishingStatus.OutcomeUnknown);
        accounts.AccountsChanged += (_, _) =>
        {
            Page = null;
            Invalidate();
        };
    }

    public RelayCommand Connect { get; }
    public RelayCommand Toggle { get; }
    public AsyncRelayCommand Reload { get; }
    public AsyncRelayCommand Approve { get; }
    public RelayCommand Publish { get; }
    public AsyncRelayCommand Reconcile { get; }
    public bool Idle { get; private set; } = true;
    public bool ShowHistory { get; private set; }
    public string ToggleLabel => ShowHistory ? "Soạn bài" : $"Lịch sử ({History.Count})";
    public string Message { get; private set; } = "";
    public AccountOverview? Page { get; private set; }
    public string Target => Page?.SelectedTarget ?? "Chọn Trang trong D02";
    public IReadOnlyList<FacebookSource> Sources { get; private set; } = [];
    public IReadOnlyList<AffiliateLink> Links { get; private set; } = [];
    public IReadOnlyList<PublishingOperation> History { get; private set; } = [];
    public PublishingOperation? Selected
    {
        get => selected;
        set { if (SetProperty(ref selected, value)) Update(); }
    }
    public string Details => Selected is not { } i ? "Chưa có lịch sử." :
        $"Facebook Pages   ·   {i.PostKind}   ·   {i.StatusLabel}\nTrang {i.AccountId}   ·   {(i.PublishedUtc ?? i.CreatedUtc).LocalDateTime:dd/MM/yyyy HH:mm:ss}\n" +
        $"ID bài   {i.PostId ?? "Chưa xác nhận"}\n{i.Permalink}\nSHA-256   {i.Digest}\n{i.PhotoHash ?? i.Destination}\n{i.Error}";
    public FacebookSource? Source
    {
        get => source;
        set
        {
            if (!SetProperty(ref source, value)) return;
            if (value?.Draft is { } draft)
            {
                Kind = 2;
                Body = ThreadsText.Compose(draft);
                Link = Links.FirstOrDefault(x => x.Id == draft.AffiliateLinkId);
            }
            else { Body = FacebookPublishingService.TestText; Link = null; }
            Invalidate();
        }
    }
    public int Kind
    {
        get => kind;
        set
        {
            if (!SetProperty(ref kind, value)) return;
            path = displayedHash = null;
            Picture = null;
            Rights = false;
            Link = null;
            Invalidate();
        }
    }
    public string Body { get => body; set { if (SetProperty(ref body, value)) Invalidate(); } }
    public bool Rights { get => rights; set { if (SetProperty(ref rights, value)) Invalidate(); } }
    public AffiliateLink? Link { get => link; set { if (SetProperty(ref link, value)) Invalidate(); } }
    public bool IsPhoto => Kind == 1;
    public bool IsLink => Kind == 2;
    public BitmapImage? Picture { get; private set; }
    public string PhotoLabel => path == null ? "JPEG hoặc PNG · tối đa 10 MB" : Path.GetFileName(path);
    public string FinalText => Body.ReplaceLineEndings("\n") + (IsLink ? "\n\n" + FacebookPublishingService.Disclosure : "");
    public string Count => $"{FinalText.Length:N0} / 5.000";
    private FacebookInput Input => new(Page?.ExternalAccountId ?? "", (FacebookKind)Kind, FinalText,
        path, Rights, Link?.Id, Link?.ConvertedUrl, Source?.Draft?.Id);
    public string? Issue => FacebookPublishingService.TextIssue(FinalText) ??
        (string.IsNullOrWhiteSpace(Body) ? "Nhập nội dung bài." :
        IsPhoto && (Picture == null || !Rights) ? "Chọn ảnh và xác nhận quyền sử dụng." :
        IsLink && (Link == null || !FacebookPublishingService.Eligible(Link)) ? "Cần liên kết đã xác minh từ D04. Muasam.pro bị chặn." :
        Page?.Status != ConnectionStatus.Connected ? "Kết nối Trang có quyền tạo nội dung ở D02." :
        History.Any(x => x.AccountId == Page.ExternalAccountId && x.Status is PublishingStatus.OutcomeUnknown or PublishingStatus.Publishing)
            ? "Cần đối soát bài trước trong Lịch sử." : null);
    public string Review => Issue ?? (approval == null ? "Sẵn sàng kiểm tra và duyệt." : "Đã duyệt · cần xác nhận riêng.");

    public void SelectPhoto(string file)
    {
        if (!Idle || !IsPhoto) return;
        Rights = false;
        path = displayedHash = null;
        Picture = null;
        Invalidate();
        try
        {
            var photo = reader.Read(file);
            using var stream = new MemoryStream(photo.Bytes);
            var preview = new BitmapImage();
            preview.BeginInit();
            preview.CacheOption = BitmapCacheOption.OnLoad;
            preview.DecodePixelWidth = 600;
            preview.StreamSource = stream;
            preview.EndInit();
            preview.Freeze();
            Picture = preview;
            path = file;
            displayedHash = photo.Digest;
        }
        catch { Message = "Ảnh không hợp lệ. Chọn JPEG hoặc PNG cục bộ, tối đa 10 MB và 24 megapixel."; }
        Update();
    }

    public Task LoadAsync() => RunAsync(async () =>
    {
        Page = (await accounts.GetAllAccountsAsync()).Single(x => x.Platform == PlatformType.Facebook);
        Links = await service.LinksAsync();
        Sources = new FacebookSource[] { new(null) }.Concat((await service.DraftsAsync()).Select(d => new FacebookSource(d))).ToArray();
        History = await service.HistoryAsync();
        Selected = History.FirstOrDefault();
        Source = null;
        Source = Sources[0];
        Kind = 0;
        Message = "";
    });

    private void Confirm()
    {
        if (approval is not { } ticket || ticket.Input != Input) return;
        feedback.ShowConfirmation("Đăng thật lên Facebook Pages?",
            $"Trang   {Target}\n\n{FinalText}\n{Link?.ConvertedUrl ?? ticket.PhotoHash}\nSHA-256   {ticket.Digest}\nChỉ đăng một bài sau khi xác nhận.",
            "Xác nhận đăng", () => approval != ticket || ticket.Input != Input ? Task.CompletedTask :
                RunAsync(async () => await CompleteAsync(await service.PublishConfirmedAsync(ticket, Input))));
    }

    private async Task CompleteAsync(PublishingOperation item)
    {
        History = await service.HistoryAsync();
        Selected = History.Single(x => x.Id == item.Id);
        ShowHistory = true;
        Message = item.Error ?? "Đã xác minh bài đăng trên Trang.";
    }

    private async Task RunAsync(Func<Task> action)
    {
        if (!Idle) return;
        Idle = false;
        approval = null;
        Message = "Đang kiểm tra…";
        Update();
        try { await action(); }
        catch (InvalidDataException e) { Message = e.Message; }
        catch (Exception e) { Message = FacebookPolicy.Error(e); }
        finally { Idle = true; Update(); }
    }

    private void Invalidate()
    {
        approval = null;
        Message = "";
        Update();
    }

    private void Update()
    {
        foreach (var name in new[] { nameof(Idle), nameof(Target), nameof(Message), nameof(Count), nameof(Review),
            nameof(IsPhoto), nameof(IsLink), nameof(Picture), nameof(PhotoLabel), nameof(FinalText), nameof(Details),
            nameof(ShowHistory), nameof(ToggleLabel), nameof(Sources), nameof(History), nameof(Links) })
            OnPropertyChanged(name);
        Approve.NotifyCanExecuteChanged();
        Publish.NotifyCanExecuteChanged();
        Reconcile.NotifyCanExecuteChanged();
        Reload.NotifyCanExecuteChanged();
        Toggle.NotifyCanExecuteChanged();
    }
}
