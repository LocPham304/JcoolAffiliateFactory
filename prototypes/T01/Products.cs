using System.Text.RegularExpressions;

namespace T01;

internal sealed record Listing(string Url, string? Title = null, string? Image = null,
    string? Converted = null, decimal? Percentage = null, decimal? EstimateVnd = null);

internal interface IAffiliateProvider
{
    Listing Import(Listing input);
}

// No network, link following, cookies or inferred commissions.
internal sealed class ManualAffiliate : IAffiliateProvider
{
    public Listing Import(Listing input)
    {
        var source = Web(input.Url);
        var path = source.AbsolutePath;
        bool product = source.IdnHost switch
        {
            "shopee.vn" or "www.shopee.vn" => Regex.IsMatch(path, @"^/(?:product/[0-9]+/[0-9]+|[^/]+-i\.[0-9]+\.[0-9]+)/?$"),
            "s.shopee.vn" or "shope.ee" or "vt.tiktok.com" => Regex.IsMatch(path, @"^/[a-zA-Z0-9_-]+/?$"),
            "shop.tiktok.com" or "shop-vn.tiktok.com" or "www.tiktok.com" or "tiktok.com" =>
                Regex.IsMatch(path, @"^/(?:view/product|(?:shop/)?[a-z]{2}/pdp/[^/]+)/[0-9]+/?$"),
            "lazada.vn" or "www.lazada.vn" => path.StartsWith("/products/", StringComparison.Ordinal) && path.EndsWith(".html", StringComparison.Ordinal),
            _ => false
        };
        if (!product || input.Percentage is < 0 or > 100 || input.EstimateVnd < 0 ||
            (input.Converted != null && Web(input.Converted) == source))
            throw new InvalidDataException("Invalid product or commission.");
        if (input.Image != null) Web(input.Image);
        return input with { Title = string.IsNullOrWhiteSpace(input.Title) ? null : input.Title.Trim() };
    }

    private static Uri Web(string raw) =>
        Uri.TryCreate(raw, UriKind.Absolute, out var url) && url.Scheme == "https" && !url.IsLoopback &&
        url.IsDefaultPort && url.UserInfo == "" && url.HostNameType == UriHostNameType.Dns && url.AbsolutePath.Length > 1
        && !raw.Any(char.IsWhiteSpace) && !raw.Contains('\\') && !raw.Any(char.IsControl)
            ? url : throw new InvalidDataException("Invalid HTTPS URL.");
}

internal interface IOpportunitySource
{
    IReadOnlyList<string> Questions { get; }
}

// Independently authored prompts, not copied community discussions.
internal sealed class Examples : IOpportunitySource
{
    public IReadOnlyList<string> Questions => [
        "Mình tìm một mẫu móc treo quần áo, có gợi ý nào không?",
        "Cần chuột không dây, nên tham khảo mẫu nào?",
        "Mình muốn bình nước bằng thép không gỉ dung tích 500 ml.",
        "Hôm nay mình dọn lại bàn làm việc."
    ];
}

internal static class Catalog
{
    // Public non-tracking product URLs and the exact subset of metadata reviewed for T01.
    public static readonly Listing[] Products =
    [
        new("https://shopee.vn/Móc-treo-quần-áo-treo-đồ-đa-năng-Inochi-giúp-quần-áo-gọn-gàng-tiết-kiệm-không-gian-i.315371027.9960132690",
            "móc treo quần áo Inochi"),
        new("https://shopee.vn/Chuột-Không-Dây-Logitech-M331-Giảm-90-Tiếng-Click-1000-DPI-Bảo-Hành-12-Tháng-i.469040198.9275336136",
            "chuột không dây Logitech M331"),
        new("https://shop.tiktok.com/us/pdp/tune-500ml-stainless-steel-water-bottle-double-walled/1732524914428318636",
            "bình nước Tune 500 ml bằng thép không gỉ")
    ];

    public static Listing[] Import(IAffiliateProvider provider) => Products.Select(provider.Import).ToArray();
}
