using AffiliateFactory.Core.Contracts;
using AffiliateFactory.Core.Entities;
using AffiliateFactory.Core.Enums;
using AffiliateFactory.Core.Validation;

namespace AffiliateFactory.Application.Services;

public sealed record ThreadsSource(ContentDraft? Draft, Product? Product, AffiliateLink? Link)
{
    public string Label => Draft == null ? "Bài thử trung tính · không liên kết" :
        $"{Product?.Title ?? "Thiếu sản phẩm"} · {Draft.UpdatedUtc.LocalDateTime:dd/MM HH:mm}";
    public string Body => Draft == null ? ThreadsText.TestText : ThreadsText.Compose(Draft);
    public ThreadsPreview Review(string body) => ThreadsText.Review(Draft, Product, Link, body);
}

// This single-use approval belongs to one account, revision and exact final text. Never persisted as a job.
public sealed class ApprovedForPublishing
{
    private int consumed;
    internal ApprovedForPublishing(string accountId, ThreadsPreview preview) => (AccountId, Preview) = (accountId, preview);
    public string AccountId { get; }
    public ThreadsPreview Preview { get; }
    internal bool Consume() => Interlocked.Exchange(ref consumed, 1) == 0;
}

public sealed class ThreadsPublishingService(IAppRepository repository, IThreadsJournal journal,
    AccountManagerService accounts, IThreadsGateway gateway, TimeProvider clock)
{
    private readonly SemaphoreSlim gate = new(1, 1);
    public event Action? Changed;
    public Task<IReadOnlyList<PublishingOperation>> HistoryAsync(CancellationToken ct = default) => journal.ReadAsync(ct);

    public async Task<IReadOnlyList<ThreadsSource>> SourcesAsync(CancellationToken ct = default)
    {
        var products = (await repository.GetProductsAsync(ct: ct)).ToDictionary(x => x.Id);
        var links = (await repository.GetAllAffiliateLinksAsync(ct: ct)).ToDictionary(x => x.Id);
        return (await repository.GetContentDraftsAsync(ct: ct))
            .Where(x => x.Channel == SocialChannel.Threads && x.ReviewStatus is not (ReviewStatus.Rejected or ReviewStatus.Archived))
            .Select(x => new ThreadsSource(x, products.GetValueOrDefault(x.ProductId), links.GetValueOrDefault(x.AffiliateLinkId ?? "")))
            .Prepend(new(null, null, null)).ToArray();
    }

    private async Task ValidateAsync(ThreadsPreview preview, CancellationToken ct)
    {
        ContentDraft? draft = preview.DraftId == null ? null :
            await repository.GetContentDraftByIdAsync(preview.DraftId, ct) ?? throw new InvalidDataException();
        var product = draft == null ? null : await repository.GetProductByIdAsync(draft.ProductId, ct);
        var link = draft?.AffiliateLinkId == null ? null : await repository.GetAffiliateLinkByIdAsync(draft.AffiliateLinkId, ct);
        var fresh = ThreadsText.Review(draft, product, link, preview.Body);
        if (fresh.Errors.Length != 0 || fresh.SourceRevision != preview.SourceRevision || fresh.Hash != preview.Hash ||
            fresh.FinalText != preview.FinalText || fresh.AiGenerated != preview.AiGenerated)
            throw new InvalidDataException("Bản duyệt không còn hợp lệ. Tải lại và kiểm tra nội dung, sản phẩm, liên kết.");
    }

    public async Task<ApprovedForPublishing> ApproveAsync(string accountId, ThreadsPreview preview, CancellationToken ct)
    {
        await ValidateAsync(preview, ct);
        var (_, quota) = await accounts.CheckPublishingAsync(accountId, ct);
        if (quota.Used >= quota.Total) throw new MetaException(MetaIssue.RateLimited);
        return new(accountId, preview);
    }

    public async Task<PublishingOperation> PublishConfirmedAsync(ApprovedForPublishing approval,
        Action<string, bool> progress, CancellationToken ct)
    {
        if (!approval.Consume() || !gate.Wait(0)) throw new InvalidOperationException("Lượt duyệt đã dùng hoặc đang bận.");
        try
        {
            var preview = approval.Preview;
            var account = approval.AccountId;
            await ValidateAsync(preview, ct);
            var now = clock.GetUtcNow();
            var item = new PublishingOperation(Guid.NewGuid().ToString("N"), account, preview.DraftId, preview.Hash,
                PublishingStatus.Publishing, now, now);
            var key = DomainValidation.ComputePublishingDeduplicationKey(SocialChannel.Threads, account, new(preview.FinalText));
            await journal.ReserveAsync(item, key, ct);
            var submitted = false;
            MetaIssue? failure = null;
            try
            {
                progress("Đang kiểm tra danh tính và hạn mức…", true);
                var (session, quota) = await accounts.CheckPublishingAsync(account, ct);
                if (quota.Used >= quota.Total) throw new MetaException(MetaIssue.RateLimited);
                var container = await session.CreateTextAsync(preview.FinalText, preview.AiGenerated, ct);
                item = item with { ContainerId = container };
                await journal.SaveAsync(item);
                progress("Chờ Threads xử lý khoảng 30 giây. Có thể hủy trước khi đăng.", true);
                await Task.Delay(TimeSpan.FromSeconds(30), clock, ct);
                if (await session.StatusAsync(container, ct) != "FINISHED")
                    throw new MetaException(MetaIssue.ApiFailure);
                await ValidateAsync(preview, ct);
                ct.ThrowIfCancellationRequested();
                progress("Đang gửi và xác minh bài đăng. Không đóng ứng dụng.", false);
                submitted = true;
                var id = await session.PublishContainerAsync(container, CancellationToken.None);
                item = item with { PostId = id };
                await journal.SaveAsync(item);
                item = Verified(item, await session.VerifyPostAsync(id, CancellationToken.None));
            }
            catch (Exception ex)
            {
                var issue = failure = (ex as MetaException)?.Issue;
                var unknown = submitted && (item.PostId != null || issue is not
                    (MetaIssue.Denied or MetaIssue.Expired or MetaIssue.RateLimited or MetaIssue.InvalidContent));
                var status = unknown ? PublishingStatus.OutcomeUnknown : issue switch
                {
                    MetaIssue.Denied or MetaIssue.Expired or MetaIssue.NotConnected => PublishingStatus.PermissionRequired,
                    MetaIssue.RateLimited or MetaIssue.InvalidContent => PublishingStatus.Blocked,
                    _ => PublishingStatus.Failed
                };
                item = item with { Status = status, Error = unknown ? "Chưa rõ kết quả. Đối soát trong lịch sử, không gửi lại." :
                    ex is InvalidDataException ? "Dữ liệu chưa hợp lệ hoặc bản duyệt đã thay đổi." : AccountManagerService.ThreadsFailure(ex) };
            }
            var saved = await FinishAsync(item);
            if (failure is MetaIssue.Denied or MetaIssue.Expired or MetaIssue.RateLimited)
                await accounts.InvalidateThreadsPermissionAsync(account, failure == MetaIssue.Expired);
            return saved;
        }
        finally { gate.Release(); }
    }

    // Read-only recovery, including operations interrupted after the durable container checkpoint.
    public async Task<PublishingOperation> ReconcileAsync(string operationId, CancellationToken ct)
    {
        if (!gate.Wait(0)) throw new InvalidOperationException();
        try
        {
            var item = (await journal.ReadAsync(ct)).Single(i => i.Id == operationId);
            if (item.Status is not (PublishingStatus.Publishing or PublishingStatus.OutcomeUnknown)
                || item.LastAttemptUtc.AddMinutes(1) > clock.GetUtcNow())
                throw new InvalidOperationException("Cần chờ ít nhất một phút trước khi đối soát.");
            ThreadsPostResult? post = null;
            string error = "Chưa xác minh được bài tương ứng. Không gửi lại.";
            try
            {
                var session = await gateway.OpenAsync(item.AccountId, ct);
                if (item.PostId != null) post = await session.VerifyPostAsync(item.PostId, ct);
                else if (item.ContainerId != null)
                    post = await session.FindPublishedAsync(item.ContainerId, item.Digest, item.CreatedUtc, ct);
            }
            catch (Exception ex) { error = AccountManagerService.ThreadsFailure(ex); }
            return await FinishAsync(post == null ? item with { Status = PublishingStatus.OutcomeUnknown, Error = error }
                : Verified(item, post));
        }
        finally { gate.Release(); }
    }

    private PublishingOperation Verified(PublishingOperation item, ThreadsPostResult post) => item with
    {
        Status = PublishingStatus.Published, PostId = post.Id, Permalink = post.Permalink,
        PublishedUtc = post.PublishedUtc ?? clock.GetUtcNow(), Error = null
    };

    private async Task<PublishingOperation> FinishAsync(PublishingOperation item)
    {
        item = item with { LastAttemptUtc = clock.GetUtcNow() };
        await journal.SaveAsync(item);
        await repository.InsertActivityLogAsync(new ActivityLogEntry(Guid.NewGuid().ToString("N"),
            "THREADS_PUBLISH", item.Id, item.Status == PublishingStatus.Published ? "Information" : "Warning",
            "Threads", item.Error ?? "Đã xác minh bài đăng Threads.", item.Status.ToString(), item.LastAttemptUtc));
        Changed?.Invoke();
        return item;
    }
}
