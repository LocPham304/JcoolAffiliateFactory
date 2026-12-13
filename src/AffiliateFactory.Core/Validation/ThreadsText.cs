using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using AffiliateFactory.Core.Entities;
using AffiliateFactory.Core.Enums;

namespace AffiliateFactory.Core.Validation;

public sealed record ThreadsPreview(string? DraftId, string Body, string FinalText, string Hash, string SourceRevision,
    int Count, bool AiGenerated, string[] Errors, string[] Warnings);

public static class ThreadsText
{
    public const string TestText = "Chào Threads! Đây là bài kiểm tra kết nối từ Jcool Affiliate Factory.";
    public static string Hash(string text) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)));
    public static bool SafePermalink(Uri url) => url.IsAbsoluteUri && url.Scheme == "https" && url.UserInfo == ""
        && url.IsDefaultPort && url.Host is "threads.net" or "www.threads.net" or "threads.com" or "www.threads.com"
        && url.AbsolutePath.Contains("/post/", StringComparison.Ordinal);
    public static string Compose(ContentDraft draft) => string.Join("\n\n",
        new[] { draft.TitleIntro, draft.BodyText, draft.CallToAction, string.Join(" ", draft.Hashtags ?? []) }
            .Where(x => !string.IsNullOrWhiteSpace(x)).Select(x => x!.Trim()));

    // Emoji are budgeted by UTF-8 bytes. Count ordinary Vietnamese letters as Unicode scalars.
    public static int Count(string text) => text.EnumerateRunes().Sum(r =>
        r.Value is >= 0x1F000 and <= 0x1FAFF or >= 0x2600 and <= 0x27BF or 0xFE0F or 0x200D
            ? r.Utf8SequenceLength : 1);

    public static ThreadsPreview Review(ContentDraft? draft, Product? product, AffiliateLink? link, string body)
    {
        var errors = new List<string>();
        var warnings = new List<string>();
        var text = body.ReplaceLineEndings("\n");
        string revision = "test";
        if (string.IsNullOrWhiteSpace(text)) errors.Add("Thiếu nội dung.");
        if (Regex.IsMatch(text.Normalize(NormalizationForm.FormKC),
            @"(?i)(?:https?\s*:|://|www\.|[\p{L}\d-]+\.[\p{L}]{2,}|(?:\d{1,3}\.){3}\d{1,3}|[。｡]|[\p{Cf}-[\u200d]])"))
            errors.Add("Không chèn đường dẫn trong phần sửa. Chỉ dùng liên kết gốc đã xác minh từ D04.");
        if (draft == null)
        {
            if (text != TestText) errors.Add("Bài thử chỉ dùng mẫu trung tính cố định, không kèm liên kết.");
        }
        else
        {
            if (draft.Channel != SocialChannel.Threads || draft.IsArchived ||
                draft.ReviewStatus is ReviewStatus.Archived or ReviewStatus.Rejected || draft.ContentType == ContentType.ManualReplyDraft)
                errors.Add("Cần bản nháp bài Threads đang hoạt động.");
            if (draft.MediaKey != null) errors.Add("T09 chỉ hỗ trợ văn bản. Không thể tự bỏ tệp đính kèm.");
            if (product == null || product.Id != draft.ProductId || product.IsArchived)
                errors.Add("Sản phẩm không còn trong kho hoạt động.");
            var disclosure = draft.DisclosureText.Trim();
            if (disclosure is not ("Đây là nội dung tiếp thị liên kết. Mình có thể nhận hoa hồng nếu bạn mua hàng qua liên kết."
                or "Đây là nội dung tiếp thị liên kết. Mình có thể nhận hoa hồng nếu bạn mua qua liên kết."))
                errors.Add("Dùng câu công khai mặc định của D06 về tiếp thị liên kết và hoa hồng.");
            if (draft.AffiliateEligibilityStatus != EligibilityStatus.Confirmed ||
                link is not { EligibilityStatus: EligibilityStatus.Confirmed, IsArchived: false } ||
                link.VerificationStatus != AffiliateVerificationStatus.ProviderVerified ||
                link.AttributionStatus is AttributionStatus.Blocked or AttributionStatus.Unverified || link.Id != draft.AffiliateLinkId ||
                link.ProductId != draft.ProductId || link.OriginalUrl != product?.SourceUrl ||
                string.IsNullOrWhiteSpace(link.ProviderName) ||
                Regex.IsMatch(link.ProviderName, @"(?i)mua[\W_]*sam[\W_]*pro") ||
                link.ConvertedUrl != draft.AppendedAffiliateUrl || string.IsNullOrEmpty(link.ConvertedUrl) ||
                link.ConvertedUrl.Any(char.IsWhiteSpace) || !Uri.TryCreate(link.ConvertedUrl, UriKind.Absolute, out var url) ||
                url.Scheme != "https" || url.UserInfo != "" || url.IsLoopback ||
                !url.IsDefaultPort || url.HostNameType != UriHostNameType.Dns || link.ConvertedUrl.Contains('\\') || url.IdnHost.TrimEnd('.').EndsWith("muasam.pro", StringComparison.OrdinalIgnoreCase))
                errors.Add("Affiliate bị chặn hoặc chưa xác minh. Kiểm tra D04, không thể đăng công khai.");
            var safety = DomainValidation.ValidateGeneratedContent(SocialChannel.Threads, null, text, null, null,
                disclosure, product?.CurrentPriceVnd, product?.OriginalPriceVnd,
                product?.MetadataStatus ?? MetadataStatus.Unverified, draft.AffiliateEligibilityStatus);
            errors.AddRange(safety.BlockingViolations);
            warnings.AddRange(safety.Warnings);
            warnings.AddRange(draft.ValidationWarnings ?? []);
            if (string.IsNullOrWhiteSpace(draft.BodyText) || disclosure.Length == 0 ||
                draft.ContentDigestSha256 != DomainValidation.ComputeContentApprovalHash(draft.Channel, draft.ProductId,
                    draft.AffiliateLinkId, draft.TitleIntro, draft.BodyText, draft.CallToAction, draft.Hashtags,
                    draft.DisclosureText, draft.AppendedAffiliateUrl, draft.PromptVersion, draft.ModelId))
                errors.Add("SHA-256 của bản nháp không khớp. Hãy lưu lại trong D06.");
            revision = Hash($"{draft.Id}|{draft.UpdatedUtc:O}|{draft.ContentDigestSha256}|{product?.UpdatedUtc:O}|{link?.UpdatedUtc:O}");
            text += "\n\n" + disclosure + "\n\n" + draft.AppendedAffiliateUrl;
        }
        var count = Count(text);
        if (count > 500) errors.Add("Vượt 500 ký tự, gồm cả công khai và đường dẫn.");
        return new(draft?.Id, body, text, Hash(text), revision, count, draft?.ModelId != null,
            errors.ToArray(), warnings.Distinct().ToArray());
    }
}
