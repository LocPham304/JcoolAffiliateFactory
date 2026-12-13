using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using AffiliateFactory.Core.Contracts;
using AffiliateFactory.Core.Entities;
using AffiliateFactory.Core.Enums;
using AffiliateFactory.Core.Validation;

namespace AffiliateFactory.Application.Services;

public sealed class FacebookApproval
{
    internal FacebookApproval(FacebookInput input, string hash, string? photoHash, string revision)
        => (Input, Digest, PhotoHash, Revision) = (input, hash, photoHash, revision);
    public FacebookInput Input { get; }
    public string Digest { get; }
    public string? PhotoHash { get; }
    internal string Revision { get; }
    private int used;
    internal bool Consume() => Interlocked.Exchange(ref used, 1) == 0;
}

public sealed class FacebookPublishingService(IAppRepository repository, IFacebookJournal journal,
    IFacebookGateway gateway, AccountManagerService accounts, IFacebookPhotoReader photos, TimeProvider clock)
{
    public const string TestText = "Xin chào! Đây là bài kiểm tra kết nối Facebook Pages từ Jcool Affiliate Factory.";
    public const string Disclosure = "Đây là nội dung tiếp thị liên kết. Mình có thể nhận hoa hồng nếu bạn mua qua liên kết.";
    private readonly SemaphoreSlim gate = new(1, 1);
    public event Action? Changed;
    public Task<IReadOnlyList<PublishingOperation>> HistoryAsync(CancellationToken ct = default) => journal.ReadAsync(ct);
    public Task<IReadOnlyList<AffiliateLink>> LinksAsync() => repository.GetAllAffiliateLinksAsync();
    public async Task<ContentDraft[]> DraftsAsync() => (await repository.GetContentDraftsAsync())
        .Where(d => d.Channel == SocialChannel.Facebook && d.ContentType == ContentType.FacebookPagePost &&
            d.ReviewStatus is not (ReviewStatus.Rejected or ReviewStatus.Archived)).ToArray();

    public static string? TextIssue(string text)
    {
        if (string.IsNullOrWhiteSpace(text) || text.Length > 5000 || text != text.Trim() ||
            text.Any(c => char.IsControl(c) && c != '\n')) return "Nhập 1–5.000 ký tự, bỏ khoảng trắng đầu và cuối.";
        if (Regex.IsMatch(text.Normalize(NormalizationForm.FormKC),
            @"(?i)(?:https?\s*:|://|www\.|[\p{L}\d-]+\.[\p{L}]{2,}|(?:\d{1,3}\.){3}\d{1,3}|[。｡]|[\p{Cf}-[\u200d]]|mua[\W_]*sam[\W_]*pro)"))
            return "Không chèn URL vào nội dung. Chọn liên kết đã xác minh từ D04.";
        return null;
    }

    public static bool Eligible(AffiliateLink link) =>
        link is { IsArchived: false, EligibilityStatus: EligibilityStatus.Confirmed,
            VerificationStatus: AffiliateVerificationStatus.ProviderVerified, AttributionStatus: AttributionStatus.ManualOnly } &&
        !string.IsNullOrWhiteSpace(link.ProviderName) && !Regex.IsMatch(link.ProviderName.Normalize(NormalizationForm.FormKC), @"(?i)mua[\W_]*sam") &&
        link.ConvertedUrl is { Length: > 0 and <= 2048 } url && !url.Any(c => char.IsControl(c) || char.IsWhiteSpace(c) || c == '\\') &&
        Uri.TryCreate(url, UriKind.Absolute, out var u) && u.Scheme == "https" && u.UserInfo == "" && !u.IsLoopback &&
        u.HostNameType == UriHostNameType.Dns && u.IsDefaultPort && u.IdnHost.Contains('.') &&
        !Regex.IsMatch(Uri.UnescapeDataString(url), @"(?i)muasam\.pro|access_token=|client_secret=|api_key=") &&
        !u.IdnHost.TrimEnd('.').EndsWith("muasam.pro", StringComparison.OrdinalIgnoreCase);

    private async Task CheckPageAsync(string page, CancellationToken ct)
    {
        var selected = (await accounts.GetAllAccountsAsync(ct)).Single(a => a.Platform == PlatformType.Facebook);
        if (selected.Status == ConnectionStatus.Expired) throw new MetaException(MetaIssue.Expired);
        if (selected.Status != ConnectionStatus.Connected || selected.ExternalAccountId != page)
            throw new MetaException(MetaIssue.NoPage);
    }

    private async Task<(FacebookApproval Ticket, FacebookPhoto? Photo)> ReviewAsync(FacebookInput input, CancellationToken ct)
    {
        await CheckPageAsync(input.PageId, ct);
        if (TextIssue(input.Text) is { } issue) throw new InvalidDataException(issue);
        if (!Enum.IsDefined(input.Kind) || (input.Kind == FacebookKind.Photo) != (input.File != null) ||
            (input.Kind == FacebookKind.Link) != (input.LinkId != null) || (input.LinkId == null) != (input.Url == null))
            throw new InvalidDataException("Loại bài và tệp hoặc liên kết không khớp.");
        if (input.File != null && !input.Authorized) throw new InvalidDataException("Cần xác nhận quyền sử dụng ảnh.");
        var photo = input.File == null ? null : photos.Read(input.File);
        var revision = "";
        if (input.LinkId != null)
        {
            var link = await repository.GetAffiliateLinkByIdAsync(input.LinkId, ct);
            if (link == null || !Eligible(link) || link.ConvertedUrl != input.Url ||
                !input.Text.EndsWith("\n\n" + Disclosure, StringComparison.Ordinal))
                throw new InvalidDataException("Liên kết bị chặn, đã thay đổi hoặc thiếu công khai hoa hồng.");
            var product = await repository.GetProductByIdAsync(link.ProductId, ct);
            if (product == null || product.IsArchived || product.SourceUrl != link.OriginalUrl)
                throw new InvalidDataException("Sản phẩm không còn phù hợp với liên kết.");
            var safety = DomainValidation.ValidateGeneratedContent(SocialChannel.Facebook, null, input.Text, null, null,
                Disclosure, product.CurrentPriceVnd, product.OriginalPriceVnd, product.MetadataStatus, link.EligibilityStatus);
            if (safety.BlockingViolations.Any()) throw new InvalidDataException("Cần kiểm tra lại dữ kiện sản phẩm trong D03.");
            revision = $"{product.UpdatedUtc:O}|{link.UpdatedUtc:O}";
        }
        if (input.DraftId != null)
        {
            var draft = await repository.GetContentDraftByIdAsync(input.DraftId, ct);
            if (draft is not { Channel: SocialChannel.Facebook, ContentType: ContentType.FacebookPagePost, IsArchived: false } ||
                draft.ReviewStatus is ReviewStatus.Archived or ReviewStatus.Rejected || draft.MediaKey != null ||
                draft.AffiliateLinkId != input.LinkId || input.LinkId == null || draft.AppendedAffiliateUrl != input.Url ||
                draft.AffiliateEligibilityStatus != EligibilityStatus.Confirmed ||
                draft.ContentDigestSha256 != DomainValidation.ComputeContentApprovalHash(draft.Channel, draft.ProductId,
                    draft.AffiliateLinkId, draft.TitleIntro, draft.BodyText, draft.CallToAction, draft.Hashtags,
                    draft.DisclosureText, draft.AppendedAffiliateUrl, draft.PromptVersion, draft.ModelId) ||
                (await repository.GetAffiliateLinkByIdAsync(input.LinkId, ct))?.ProductId != draft.ProductId)
                throw new InvalidDataException("Bản nháp sản phẩm cần liên kết gốc đủ điều kiện và đúng kênh.");
            revision += $"|{draft.Id}|{draft.UpdatedUtc:O}|{draft.ContentDigestSha256}";
        }
        var digest = ThreadsText.Hash(JsonSerializer.Serialize(new { input.PageId, input.Kind, input.Text, input.Url, Photo = photo?.Digest }));
        return (new(input, digest, photo?.Digest, revision), photo);
    }

    public async Task<FacebookApproval> ApproveAsync(FacebookInput input, CancellationToken ct = default)
    {
        var (ticket, _) = await ReviewAsync(input, ct);
        await gateway.OpenPageAsync(input.PageId, ct);
        return ticket;
    }

    public async Task<PublishingOperation> PublishConfirmedAsync(FacebookApproval ticket, FacebookInput current, CancellationToken ct = default)
    {
        if (!ticket.Consume() || ticket.Input != current || !gate.Wait(0))
            throw new InvalidDataException("Lượt duyệt đã thay đổi, đã dùng hoặc đang bận.");
        try
        {
            var session = await gateway.OpenPageAsync(current.PageId, ct);
            var (fresh, photo) = await ReviewAsync(current, ct);
            if (fresh.Digest != ticket.Digest || fresh.Revision != ticket.Revision)
                throw new InvalidDataException("Ảnh hoặc nguồn đã thay đổi. Hãy duyệt lại.");
            var now = clock.GetUtcNow();
            var item = new PublishingOperation(Guid.NewGuid().ToString("N"), current.PageId, current.DraftId,
                ticket.Digest, PublishingStatus.Publishing, now, now, PostKind: current.Kind.ToString(),
                PhotoHash: photo?.Digest, Destination: current.Url, MessageHash: ThreadsText.Hash(current.Text));
            await journal.ReserveAsync(item, "facebook:" + ticket.Digest, ct);
            try
            {
                item = item with { PostId = await session.SendAsync(current.Text, current.Url, photo, ct) };
            }
            catch (MetaException e) when (item.PostId == null && e.Issue is MetaIssue.Denied or MetaIssue.Expired
                or MetaIssue.RateLimited or MetaIssue.InvalidContent)
            {
                var status = e.Issue switch
                {
                    MetaIssue.Denied or MetaIssue.Expired => PublishingStatus.PermissionRequired,
                    MetaIssue.RateLimited => PublishingStatus.Blocked,
                    _ => PublishingStatus.Failed
                };
                return await FinishAsync(item with { Status = status, Error = FacebookPolicy.Error(e) });
            }
            catch { return await UnknownAsync(item); }
            await journal.SaveAsync(item);
            return await VerifyAsync(item, session, ct);
        }
        finally { gate.Release(); }
    }

    public async Task<PublishingOperation> ReconcileAsync(string id, CancellationToken ct = default)
    {
        if (!gate.Wait(0)) throw new InvalidDataException("Đang xử lý bài khác.");
        try
        {
            var item = (await journal.ReadAsync(ct)).Single(x => x.Id == id);
            if (item.Status is not (PublishingStatus.Publishing or PublishingStatus.OutcomeUnknown) ||
                clock.GetUtcNow() < item.LastAttemptUtc.AddMinutes(1))
                throw new InvalidDataException("Chỉ đối soát bài chưa rõ sau ít nhất một phút.");
            await CheckPageAsync(item.AccountId, ct);
            var session = await gateway.OpenPageAsync(item.AccountId, ct);
            return await VerifyAsync(item, session, ct);
        }
        finally { gate.Release(); }
    }

    private async Task<PublishingOperation> VerifyAsync(PublishingOperation item, IFacebookSession session, CancellationToken ct)
    {
        FacebookResult? post;
        try { post = await session.ReadAsync(item, ct); }
        catch { post = null; }
        if (post == null) return await UnknownAsync(item);
        return await FinishAsync(item with { PostId = post.Id, PublishedUtc = post.Published,
            Permalink = post.Permalink, Status = PublishingStatus.Published, Error = null });
    }

    private Task<PublishingOperation> UnknownAsync(PublishingOperation item) => FinishAsync(item with
    {
        Status = PublishingStatus.OutcomeUnknown, Error = "Chưa xác minh được bài. Kiểm tra Trang và đối soát, không gửi lại."
    });

    private async Task<PublishingOperation> FinishAsync(PublishingOperation item)
    {
        item = item with { LastAttemptUtc = clock.GetUtcNow() };
        await journal.SaveAsync(item);
        await repository.InsertActivityLogAsync(new ActivityLogEntry(Guid.NewGuid().ToString("N"),
            "FACEBOOK_PUBLISH", item.Id, item.Error == null ? "Information" : "Warning", "Facebook",
            item.Error ?? "Đã xác minh bài đăng Facebook.", item.Status.ToString(), item.LastAttemptUtc));
        Changed?.Invoke();
        return item;
    }
}
