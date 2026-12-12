using AffiliateFactory.Core.Contracts;
using AffiliateFactory.Core.Entities;
using AffiliateFactory.Core.Enums;
using AffiliateFactory.Core.Validation;

namespace AffiliateFactory.Application.Services;

public sealed class PublishingService(IAppRepository repository, TimeProvider clock)
{
    public async Task<string> SendLiveAsync(
        ISocialPublisher publisher,
        SocialPost post,
        string? contentDraftId,
        string? replyDraftId,
        Func<SocialChannel, SocialTarget, SocialPost, bool> confirmThisSend,
        CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var target = await publisher.AccountAsync(ct);
        var dedupKey = DomainValidation.ComputePublishingDeduplicationKey(publisher.Service, target.Id, post);

        var existing = await repository.GetPublishingReceiptByKeyAsync(dedupKey, ct);
        if (existing != null)
            throw new InvalidOperationException("Phát hiện yêu cầu trùng lặp hoặc chưa hoàn tất đối soát.");

        if (!confirmThisSend(publisher.Service, target, post))
            throw new OperationCanceledException("Người vận hành đã từ chối xác nhận đăng bài.");

        ct.ThrowIfCancellationRequested();
        var now = clock.GetUtcNow();
        var receipt = new PublishingReceipt(
            Id: Guid.NewGuid().ToString("N"),
            DeduplicationKey: dedupKey,
            Channel: publisher.Service,
            TargetId: target.Id,
            ContentDraftId: contentDraftId,
            ReplyDraftId: replyDraftId,
            Status: PublishingStatus.Pending,
            RemotePostId: null,
            IsDryRun: false,
            AttemptedUtc: now,
            UpdatedUtc: now);

        await repository.UpsertPublishingReceiptAsync(receipt, ct);

        try
        {
            var postId = await publisher.PublishAsync(target, post, ct);
            if (!DomainValidation.IsValidRemotePostId(postId))
                throw new InvalidDataException("Mã bài đăng trả về không đúng định dạng.");

            var published = receipt with
            {
                Status = PublishingStatus.Published,
                RemotePostId = postId,
                UpdatedUtc = clock.GetUtcNow()
            };
            await repository.UpsertPublishingReceiptAsync(published, ct);
            return postId;
        }
        catch
        {
            var needsReconciliation = receipt with
            {
                Status = PublishingStatus.NeedsReconciliation,
                UpdatedUtc = clock.GetUtcNow()
            };
            await repository.UpsertPublishingReceiptAsync(needsReconciliation, CancellationToken.None);
            throw;
        }
    }

    public async Task<PublishingReceipt> LogDryRunAsync(
        SocialChannel channel,
        string targetId,
        SocialPost post,
        string? contentDraftId,
        CancellationToken ct)
    {
        var dedupKey = DomainValidation.ComputePublishingDeduplicationKey(channel, $"dryrun:{targetId}", post);
        var now = clock.GetUtcNow();
        var receipt = new PublishingReceipt(
            Id: Guid.NewGuid().ToString("N"),
            DeduplicationKey: dedupKey,
            Channel: channel,
            TargetId: targetId,
            ContentDraftId: contentDraftId,
            ReplyDraftId: null,
            Status: PublishingStatus.DryRunLogged,
            RemotePostId: null,
            IsDryRun: true,
            AttemptedUtc: now,
            UpdatedUtc: now);

        await repository.UpsertPublishingReceiptAsync(receipt, ct);
        return receipt;
    }
}
