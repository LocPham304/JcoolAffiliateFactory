using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using AffiliateFactory.Core.Contracts;
using AffiliateFactory.Core.Enums;

namespace AffiliateFactory.Core.Validation;

public static class PacificDayHelper
{
    private static readonly TimeZoneInfo PacificZone = ResolvePacificZone();

    private static TimeZoneInfo ResolvePacificZone()
    {
        try { return TimeZoneInfo.FindSystemTimeZoneById("Pacific Standard Time"); }
        catch (TimeZoneNotFoundException) { return TimeZoneInfo.FindSystemTimeZoneById("America/Los_Angeles"); }
    }

    public static string GetPacificDate(DateTimeOffset nowUtc) =>
        TimeZoneInfo.ConvertTime(nowUtc, PacificZone).ToString("yyyy-MM-dd");
}

public static class DomainValidation
{
    private static readonly string[] ProhibitedFabricationMarkers =
    [
        "chính hãng",
        "mình đã mua",
        "giảm 50%",
        "trị bệnh",
        "chữa bệnh",
        "đảm bảo 100%"
    ];

    public static Uri ValidateWebUri(string raw, bool allowHttp = false)
    {
        if (string.IsNullOrWhiteSpace(raw) ||
            !Uri.TryCreate(raw.Trim(), UriKind.Absolute, out var uri) ||
            (allowHttp ? uri.Scheme is not ("https" or "http") : uri.Scheme != "https") ||
            uri.IsLoopback ||
            !uri.IsDefaultPort ||
            uri.UserInfo.Length != 0 ||
            uri.HostNameType != UriHostNameType.Dns ||
            uri.AbsolutePath.Length <= 1 ||
            raw.Trim().Any(char.IsWhiteSpace) ||
            raw.Contains('\\') ||
            raw.Any(char.IsControl))
        {
            throw new InvalidDataException(allowHttp ? "URL HTTP/HTTPS không hợp lệ hoặc không an toàn." : "URL HTTPS không hợp lệ.");
        }

        return uri;
    }

    public static Uri ValidateHttpsUri(string raw) => ValidateWebUri(raw, allowHttp: false);

    public static (string Marketplace, string ProductKey) ValidateSupportedProductUrl(string rawUrl, bool allowOtherMarketplace = false)
    {
        var source = ValidateWebUri(rawUrl, allowHttp: true);
        var path = source.AbsolutePath.TrimEnd('/');

        if (source.IdnHost is "shopee.vn" or "www.shopee.vn")
        {
            var match = Regex.Match(path, @"(?:-i\.|/product/)([0-9]{1,22})[./]([0-9]{1,22})\z");
            if (match.Success)
                return ("Shopee", $"shopee-vn-{match.Groups[1].Value}-{match.Groups[2].Value}");
        }

        if (source.IdnHost is "s.shopee.vn" or "shope.ee" or "vn.shp.ee")
        {
            if (Regex.IsMatch(path, @"\A/[a-zA-Z0-9_-]+\z"))
                return ("Shopee", $"shopee-short-{path[1..]}");
        }

        if (source.IdnHost is "shop.tiktok.com" or "shop-vn.tiktok.com" or "www.tiktok.com" or "tiktok.com")
        {
            var pdp = Regex.Match(path, @"\A/(?:shop/)?([a-z]{2})/pdp/[^/]+/([0-9]{1,22})\z");
            if (pdp.Success)
                return ("TikTokShop", $"tiktok-{pdp.Groups[1].Value}-{pdp.Groups[2].Value}");

            var view = Regex.Match(path, @"\A/view/product/([0-9]{1,22})\z");
            if (view.Success)
                return ("TikTokShop", $"tiktok-vn-{view.Groups[1].Value}");
        }

        if (source.IdnHost == "vt.tiktok.com" && Regex.IsMatch(path, @"\A/[a-zA-Z0-9_-]+\z"))
            return ("TikTokShop", $"tiktok-short-{path[1..]}");

        if (source.IdnHost is "lazada.vn" or "www.lazada.vn" or "s.lazada.vn")
        {
            if (source.IdnHost == "s.lazada.vn" && Regex.IsMatch(path, @"\A/[a-zA-Z0-9._-]+\z"))
                return ("Lazada", $"lazada-short-{path[1..]}");
            if (path.StartsWith("/products/", StringComparison.Ordinal) && path.EndsWith(".html", StringComparison.Ordinal))
            {
                var itemMatch = Regex.Match(path, @"-i([0-9]{1,22})(?:-s[0-9]{1,22})?\.html\z");
                if (itemMatch.Success)
                    return ("Lazada", $"lazada-vn-{itemMatch.Groups[1].Value}");

                var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(path)))[..12].ToLowerInvariant();
                return ("Lazada", $"lazada-vn-{hash}");
            }
        }

        if (allowOtherMarketplace)
        {
            var normalized = $"{source.IdnHost.ToLowerInvariant()}{path}";
            var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(normalized)))[..16].ToLowerInvariant();
            return ("Other", $"other-{hash}");
        }

        throw new InvalidDataException("URL sản phẩm không thuộc sàn hoặc định dạng được hỗ trợ.");
    }

    public static string ValidateConvertedAffiliateUrl(string rawConvertedUrl, string originalProductUrl)
    {
        var trimmed = rawConvertedUrl?.Trim() ?? "";
        var convertedUri = ValidateWebUri(trimmed, allowHttp: true);
        var originalUri = ValidateWebUri(originalProductUrl, allowHttp: true);
        if (string.Equals(convertedUri.AbsoluteUri, originalUri.AbsoluteUri, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("URL affiliate đã chuyển đổi phải khác URL sản phẩm gốc.");
        // Preserve exact trimmed string including all attribution query parameters.
        return trimmed;
    }

    public static CommissionBreakdown CalculateCommission(
        decimal? productPriceVnd,
        decimal? commissionPercent,
        decimal? providerReportedEstimatedVnd)
    {
        if (productPriceVnd < 0)
            throw new InvalidDataException("Giá sản phẩm không được âm.");
        if (commissionPercent is < 0 or > 100)
            throw new InvalidDataException("Phần trăm hoa hồng phải nằm trong khoảng 0 đến 100.");
        if (providerReportedEstimatedVnd < 0)
            throw new InvalidDataException("Hoa hồng ước tính không được âm.");

        decimal? gross = productPriceVnd is { } price && commissionPercent is { } pct
            ? Math.Round(price * (pct / 100m), 2, MidpointRounding.AwayFromZero)
            : null;

        return new CommissionBreakdown(
            ProductPriceVnd: productPriceVnd,
            CommissionPercent: commissionPercent,
            EstimatedGrossCommissionVnd: gross,
            ProviderReportedEstimatedVnd: providerReportedEstimatedVnd,
            ActualConfirmedCommissionVnd: null,
            WithdrawableBalanceVnd: null);
    }

    public static AffiliateListing ValidateAffiliateListing(AffiliateListing input)
    {
        var source = ValidateHttpsUri(input.Url);
        ValidateSupportedProductUrl(input.Url);

        if (input.Percentage is < 0 or > 100)
            throw new InvalidDataException("Phần trăm hoa hồng phải nằm trong khoảng 0 đến 100.");

        if (input.EstimateVnd < 0)
            throw new InvalidDataException("Hoa hồng ước tính không được âm.");

        if (input.Converted != null)
        {
            var converted = ValidateHttpsUri(input.Converted);
            if (converted == source)
                throw new InvalidDataException("URL đã chuyển đổi phải khác URL gốc.");
        }

        if (input.Image != null)
            ValidateHttpsUri(input.Image);

        return input with
        {
            Title = string.IsNullOrWhiteSpace(input.Title) ? null : input.Title.Trim()
        };
    }

    public static string ComputeDraftDigest(SocialChannel channel, string text, string disclosure, IReadOnlyList<string>? mediaDigests = null)
    {
        if (string.IsNullOrWhiteSpace(text))
            throw new InvalidDataException("Nội dung bản nháp không được để trống.");
        if (string.IsNullOrWhiteSpace(disclosure))
            throw new InvalidDataException("Thiếu thông báo tiếp thị liên kết.");

        var builder = new StringBuilder();
        builder.Append(channel).Append('\n').Append(text.Normalize().Trim()).Append('\n').Append(disclosure.Normalize().Trim());
        if (mediaDigests != null)
        {
            foreach (var digest in mediaDigests)
                builder.Append('\n').Append(digest);
        }

        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(builder.ToString())));
    }

    public static string ComputePublishingDeduplicationKey(SocialChannel channel, string targetId, SocialPost post)
    {
        if (string.IsNullOrWhiteSpace(targetId))
            throw new InvalidDataException("Thiếu mã đích xuất bản.");
        if (string.IsNullOrWhiteSpace(post.Text))
            throw new InvalidDataException("Nội dung bài đăng không được để trống.");
        if (post.Link != null)
            ValidateHttpsUri(post.Link.AbsoluteUri);

        var normalized = Regex.Replace(post.Text.Normalize().Trim(), @"\s+", " ");
        var identity = $"{channel}\n{targetId.Trim()}\n{normalized}\n{post.Link?.AbsoluteUri}";
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(identity)));
    }

    public static void EnsureNoProhibitedFabrication(string text)
    {
        var lower = text.ToLowerInvariant();
        foreach (var marker in ProhibitedFabricationMarkers)
        {
            if (lower.Contains(marker, StringComparison.Ordinal))
                throw new InvalidDataException($"Nội dung chứa tuyên bố thiếu căn cứ bị chặn: '{marker}'.");
        }
    }

    public sealed record ContentSafetyReport(
        IReadOnlyList<string> BlockingViolations,
        IReadOnlyList<string> Warnings)
    {
        public bool HasBlockingViolations => BlockingViolations.Count > 0;
    }

    public static int GetPlatformCharacterLimit(SocialChannel channel) =>
        channel == SocialChannel.Threads ? 500 : 2000;

    public static ContentSafetyReport ValidateGeneratedContent(
        SocialChannel channel,
        string? titleOrHook,
        string body,
        string? callToAction,
        IReadOnlyList<string>? hashtags,
        string? disclosure,
        decimal? storedCurrentPriceVnd,
        decimal? storedOriginalPriceVnd,
        MetadataStatus metadataStatus,
        EligibilityStatus affiliateEligibilityStatus,
        bool allowOperatorPersonalExperience = false)
    {
        List<string> violations = [];
        List<string> warnings = [];

        var combined = string.Join("\n",
            new[] { titleOrHook, body, callToAction, hashtags is { Count: > 0 } ? string.Join(" ", hashtags) : null }
            .Where(s => !string.IsNullOrWhiteSpace(s)));
        var lower = combined.ToLowerInvariant();

        if (string.IsNullOrWhiteSpace(body))
            violations.Add("Nội dung chính (Body) không được để trống.");

        // 1. Authenticity, medical, false urgency, fake ratings/sales
        string[] authenticityMarkers = ["chính hãng", "hàng thật 100%", "auth 100%", "đảm bảo 100%", "cam kết chính hãng"];
        foreach (var m in authenticityMarkers)
        {
            if (lower.Contains(m, StringComparison.Ordinal))
                violations.Add($"Chặn tuyên bố chưa kiểm chứng về nguồn gốc/chính hãng: '{m}'.");
        }

        string[] medicalMarkers = ["trị bệnh", "chữa bệnh", "khỏi bệnh", "điều trị bệnh", "chữa dứt điểm", "hiệu quả y khoa"];
        foreach (var m in medicalMarkers)
        {
            if (lower.Contains(m, StringComparison.Ordinal))
                violations.Add($"Chặn tuyên bố y tế/sức khỏe chưa kiểm chứng: '{m}'.");
        }

        string[] urgencyMarkers = ["chỉ còn 1", "sắp hết hàng", "cháy hàng", "duy nhất hôm nay", "nhanh tay kẻo hết", "còn vài suất"];
        foreach (var m in urgencyMarkers)
        {
            if (lower.Contains(m, StringComparison.Ordinal))
                violations.Add($"Chặn tuyên bố khan hiếm/tồn kho giả tạo: '{m}'.");
        }

        if (Regex.IsMatch(lower, @"\b[45](?:[.,]\d)?\s*(?:sao|\*)\b|\bđã\s*bán\s*\d+|hàng\s*(?:nghìn|ngàn|trăm)\s*(?:lượt\s*mua|đánh\s*giá)|review\s*5\s*(?:sao|\*)"))
            violations.Add("Chặn tuyên bố xếp hạng sao, lượt bán hoặc đánh giá giả định chưa có trong metadata.");

        if (!allowOperatorPersonalExperience)
        {
            string[] personalMarkers = ["mình đã mua", "mình đã dùng", "tôi đã mua", "tôi đã dùng", "trải nghiệm thực tế của mình", "sau khi mình sử dụng"];
            foreach (var m in personalMarkers)
            {
                if (lower.Contains(m, StringComparison.Ordinal))
                    violations.Add($"Chặn trải nghiệm cá nhân chưa được người vận hành cung cấp: '{m}'.");
            }
        }

        // 2. AI must never invent or embed URLs inside generated text (URLs are appended deterministically)
        if (Regex.IsMatch(combined, @"https?://\S+|www\.\S+", RegexOptions.IgnoreCase))
            violations.Add("AI không được phép tự sinh hoặc chèn URL trong nội dung; liên kết affiliate hợp lệ chỉ được gắn tự động sau bước sinh.");

        // 3. Discount percentage fabrication check
        var discountMatch = Regex.Match(lower, @"(?:giảm|sale|off)\s*(\d{1,2})\s*%");
        if (discountMatch.Success)
        {
            if (storedCurrentPriceVnd is null || storedOriginalPriceVnd is null || storedOriginalPriceVnd <= storedCurrentPriceVnd)
            {
                violations.Add($"Chặn tuyên bố phần trăm giảm giá ('{discountMatch.Value}') khi kho không có đủ Giá gốc > Giá hiện tại.");
            }
            else
            {
                var actualPct = (int)Math.Round((storedOriginalPriceVnd.Value - storedCurrentPriceVnd.Value) / storedOriginalPriceVnd.Value * 100m, MidpointRounding.AwayFromZero);
                var claimedPct = int.Parse(discountMatch.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture);
                if (Math.Abs(actualPct - claimedPct) > 2)
                    violations.Add($"Tuyên bố giảm {claimedPct}% không khớp dữ liệu kho (mức chênh lệch thực tế ~{actualPct}%).");
            }
        }

        // 4. Invented VND price check when price metadata is missing
        if (storedCurrentPriceVnd is null &&
            Regex.IsMatch(lower, @"\b\d{1,3}(?:[.,]\d{3})+\s*(?:đ|₫|vnd|vnđ)\b|\b\d+\s*k\b"))
        {
            violations.Add("Chặn thông tin giá tiền được AI tự suy diễn khi sản phẩm trong kho chưa có giá hiện tại.");
        }

        // Non-blocking informational warnings
        if (string.IsNullOrWhiteSpace(disclosure))
            warnings.Add("Thiếu thông báo công khai tiếp thị liên kết (Affiliate Disclosure).");

        if (storedCurrentPriceVnd.HasValue)
            warnings.Add($"Giá tham khảo ({storedCurrentPriceVnd.Value:N0} ₫) có thể thay đổi theo thời điểm trên sàn; vui lòng đối chiếu lại trước khi chia sẻ.");
        else
            warnings.Add("Sản phẩm chưa có giá hiện tại trong kho; nội dung không nêu giá cụ thể.");

        if (metadataStatus != MetadataStatus.ManualVerified)
            warnings.Add("Metadata sản phẩm ở trạng thái chưa rà soát thủ công (Unverified); hãy kiểm tra kỹ trước khi duyệt.");

        if (affiliateEligibilityStatus != EligibilityStatus.Confirmed)
            warnings.Add("Muasam.pro đang ở trạng thái MANUAL ONLY / QUẢNG BÁ CÔNG KHAI: BLOCKED — chỉ phục vụ chuẩn bị nội dung cục bộ, không xuất link affiliate như bài quảng bá công khai.");

        var fullPreviewLen = ComputePreviewCharacterCount(titleOrHook, body, callToAction, hashtags, disclosure);
        var limit = GetPlatformCharacterLimit(channel);
        if (fullPreviewLen > limit)
            warnings.Add($"Độ dài nội dung ({fullPreviewLen} ký tự) vượt ngưỡng khuyến nghị của {channel} ({limit} ký tự). Hệ thống không tự cắt xén; vui lòng rút gọn thủ công nếu cần.");

        return new ContentSafetyReport(violations, warnings);
    }

    public static int ComputePreviewCharacterCount(
        string? titleOrHook,
        string body,
        string? callToAction,
        IReadOnlyList<string>? hashtags,
        string? disclosure)
    {
        var parts = new List<string>();
        if (!string.IsNullOrWhiteSpace(titleOrHook)) parts.Add(titleOrHook.Trim());
        if (!string.IsNullOrWhiteSpace(body)) parts.Add(body.Trim());
        if (!string.IsNullOrWhiteSpace(callToAction)) parts.Add(callToAction.Trim());
        if (hashtags is { Count: > 0 })
        {
            var tagLine = string.Join(" ", hashtags.Where(h => !string.IsNullOrWhiteSpace(h)).Select(h => h.Trim()));
            if (!string.IsNullOrWhiteSpace(tagLine)) parts.Add(tagLine);
        }
        if (!string.IsNullOrWhiteSpace(disclosure)) parts.Add(disclosure.Trim());
        return string.Join("\n\n", parts).Length;
    }

    public static string ComputeContentApprovalHash(
        SocialChannel channel,
        string productId,
        string? affiliateLinkId,
        string? titleIntro,
        string bodyText,
        string? callToAction,
        IReadOnlyList<string>? hashtags,
        string disclosureText,
        string? appendedAffiliateUrl,
        string? promptVersion,
        string? modelId)
    {
        if (string.IsNullOrWhiteSpace(bodyText))
            throw new InvalidDataException("Nội dung bản nháp không được để trống.");
        if (string.IsNullOrWhiteSpace(disclosureText))
            throw new InvalidDataException("Thiếu thông báo công khai tiếp thị liên kết.");

        var tagCanon = hashtags is { Count: > 0 }
            ? string.Join(" ", hashtags.Where(h => !string.IsNullOrWhiteSpace(h)).Select(h => h.Trim()))
            : "";

        var canonical = string.Join("\n",
            channel.ToString(),
            productId.Trim(),
            affiliateLinkId?.Trim() ?? "",
            titleIntro?.Normalize().Trim() ?? "",
            bodyText.Normalize().Trim(),
            callToAction?.Normalize().Trim() ?? "",
            tagCanon.Normalize(),
            disclosureText.Normalize().Trim(),
            appendedAffiliateUrl?.Trim() ?? "",
            promptVersion?.Trim() ?? "",
            modelId?.Trim() ?? "");

        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(canonical)));
    }

    public static bool IsValidRemotePostId(string id) =>
        Regex.IsMatch(id, @"\A[0-9]+(?:_[0-9]+)?\z");
}
