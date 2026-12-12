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

    public static Uri ValidateHttpsUri(string raw)
    {
        if (string.IsNullOrWhiteSpace(raw) ||
            !Uri.TryCreate(raw, UriKind.Absolute, out var uri) ||
            uri.Scheme != "https" ||
            uri.IsLoopback ||
            !uri.IsDefaultPort ||
            uri.UserInfo.Length != 0 ||
            uri.HostNameType != UriHostNameType.Dns ||
            uri.AbsolutePath.Length <= 1 ||
            raw.Any(char.IsWhiteSpace) ||
            raw.Contains('\\') ||
            raw.Any(char.IsControl))
        {
            throw new InvalidDataException("URL HTTPS không hợp lệ.");
        }

        return uri;
    }

    public static (string Marketplace, string ProductKey) ValidateSupportedProductUrl(string rawUrl)
    {
        var source = ValidateHttpsUri(rawUrl);
        var path = source.AbsolutePath.TrimEnd('/');

        if (source.IdnHost is "shopee.vn" or "www.shopee.vn")
        {
            var match = Regex.Match(path, @"(?:-i\.|/product/)([0-9]{1,22})[./]([0-9]{1,22})\z");
            if (match.Success)
                return ("Shopee", $"shopee-vn-{match.Groups[1].Value}-{match.Groups[2].Value}");
        }

        if (source.IdnHost is "s.shopee.vn" or "shope.ee")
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

        if (source.IdnHost is "lazada.vn" or "www.lazada.vn" &&
            path.StartsWith("/products/", StringComparison.Ordinal) &&
            path.EndsWith(".html", StringComparison.Ordinal))
        {
            var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(path)))[..12].ToLowerInvariant();
            return ("Lazada", $"lazada-vn-{hash}");
        }

        throw new InvalidDataException("URL sản phẩm không thuộc sàn hoặc định dạng được hỗ trợ.");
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
