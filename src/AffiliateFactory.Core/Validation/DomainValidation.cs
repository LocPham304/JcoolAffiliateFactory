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

    public static bool IsValidRemotePostId(string id) =>
        Regex.IsMatch(id, @"\A[0-9]+(?:_[0-9]+)?\z");
}
