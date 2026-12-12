using AffiliateFactory.Core.Contracts;
using AffiliateFactory.Core.Entities;
using AffiliateFactory.Core.Enums;
using AffiliateFactory.Core.Validation;

namespace AffiliateFactory.Application.Services;

public sealed class DraftReviewService(IAppRepository repository, TimeProvider clock)
{
    public const string DefaultDisclosure =
        "Đây là nội dung tiếp thị liên kết. Mình có thể nhận hoa hồng nếu bạn mua qua liên kết.";

    public async Task<ContentDraft> StageDraftAsync(
        string productId,
        SocialChannel channel,
        string? titleIntro,
        string bodyText,
        string disclosureText,
        string? mediaKey,
        IReadOnlyList<string>? mediaDigests,
        bool isDryRun,
        CancellationToken ct)
    {
        DomainValidation.EnsureNoProhibitedFabrication(bodyText);
        var digest = DomainValidation.ComputeDraftDigest(channel, bodyText, disclosureText, mediaDigests);
        var now = clock.GetUtcNow();

        var draft = new ContentDraft(
            Id: Guid.NewGuid().ToString("N"),
            ProductId: productId,
            Channel: channel,
            TitleIntro: string.IsNullOrWhiteSpace(titleIntro) ? null : titleIntro.Trim(),
            BodyText: bodyText.Trim(),
            DisclosureText: disclosureText.Trim(),
            MediaKey: mediaKey,
            ContentDigestSha256: digest,
            ReviewStatus: ReviewStatus.Pending,
            IsDryRun: isDryRun,
            ReviewedUtc: null,
            CreatedUtc: now,
            UpdatedUtc: now);

        await repository.UpsertContentDraftAsync(draft, ct);
        return draft;
    }

    public async Task<ContentDraft> ApplyDryRunReviewAsync(string draftId, string commandWithDigest, CancellationToken ct)
    {
        var draft = await repository.GetContentDraftByIdAsync(draftId, ct)
            ?? throw new InvalidOperationException("Không tìm thấy bản nháp.");

        var expectedApprove = "APPROVE " + draft.ContentDigestSha256;
        var expectedReject = "REJECT " + draft.ContentDigestSha256;

        ReviewStatus status;
        if (string.Equals(commandWithDigest, expectedApprove, StringComparison.Ordinal))
            status = ReviewStatus.ApprovedDryOnly;
        else if (string.Equals(commandWithDigest, expectedReject, StringComparison.Ordinal))
            status = ReviewStatus.Rejected;
        else
            throw new InvalidDataException("Lệnh duyệt hoặc mã SHA-256 không khớp bản nháp hiện tại.");

        var now = clock.GetUtcNow();
        var updated = draft with
        {
            ReviewStatus = status,
            ReviewedUtc = now,
            UpdatedUtc = now
        };
        await repository.UpsertContentDraftAsync(updated, ct);
        return updated;
    }
}
