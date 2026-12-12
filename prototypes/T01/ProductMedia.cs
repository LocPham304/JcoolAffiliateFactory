using System.Drawing;
using System.Drawing.Imaging;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace T01;

// One folder per marketplace item, never per category, title, array index or referral link.
internal sealed record Gallery(string Key, bool IsIllustration, string[] Files)
{
    public string Description => $"{Key} | {Files.Length} ảnh | " +
        (IsIllustration ? "minh họa AI, chưa xác minh ngoại hình hàng thật" : "ảnh gốc do người vận hành xác nhận");
}

internal sealed class ProductMedia(string directory)
{
    private sealed record Source(string ProductUrl, bool ApprovedForUse, string[] Images);

    public static string Key(string url)
    {
        var uri = new Uri(new ManualAffiliate().Import(new Listing(url)).Url);
        var path = uri.AbsolutePath.TrimEnd('/');
        if (uri.IdnHost is "shopee.vn" or "www.shopee.vn")
        {
            var match = Regex.Match(path, @"(?:-i\.|/product/)([0-9]{1,22})[./]([0-9]{1,22})\z");
            if (match.Success) return $"shopee-vn-{match.Groups[1].Value}-{match.Groups[2].Value}";
        }
        if (uri.IdnHost == "shop.tiktok.com")
        {
            var match = Regex.Match(path, @"\A/([a-z]{2})/pdp/[^/]+/([0-9]{1,22})\z");
            if (match.Success) return $"tiktok-{match.Groups[1].Value}-{match.Groups[2].Value}";
        }
        if (uri.IdnHost == "shop-vn.tiktok.com" && Regex.IsMatch(path, @"\A/view/product/[0-9]{1,22}\z"))
            return "tiktok-vn-" + path.Split('/')[^1];
        throw new InvalidDataException("Need a full product URL with an identifiable market and product ID.");
    }

    private static string? Illustration(string key) => key switch
    {
        "shopee-vn-315371027-9960132690" => "t01-hangers.png",
        "shopee-vn-469040198-9275336136" => "t01-mouse.png",
        "tiktok-us-1732524914428318636" => "t01-bottle.png",
        "shopee-vn-1564590253-27989187101" => "t01-outfits.png",
        _ => null
    };

    public Gallery Resolve(string originalUrl, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var key = Key(originalUrl);
        var folder = Path.Combine(directory, "sources", key);
        var manifest = Path.Combine(folder, "source.json");
        if (File.Exists(manifest))
        {
            // A supplied but mismatched or unapproved set is a review issue. Never silently substitute.
            var source = JsonSerializer.Deserialize<Source>(File.ReadAllBytes(manifest));
            if (source is not { ApprovedForUse: true, Images.Length: >= 1 and <= 4 } ||
                Key(source.ProductUrl) != key ||
                source.Images.Distinct(StringComparer.OrdinalIgnoreCase).Count() != source.Images.Length)
                throw new InvalidDataException();
            var paths = source.Images.Select(file =>
            {
                if (!Regex.IsMatch(file, @"\A[a-zA-Z0-9_-]{1,80}\.(?:png|jpg|jpeg)\z", RegexOptions.IgnoreCase))
                    throw new InvalidDataException();
                var full = Path.Combine(folder, file);
                if (!File.Exists(full) || File.GetAttributes(full).HasFlag(FileAttributes.ReparsePoint))
                    throw new InvalidDataException();
                using var image = Image.FromFile(full);
                if (!image.RawFormat.Equals(ImageFormat.Jpeg) && !image.RawFormat.Equals(ImageFormat.Png))
                    throw new InvalidDataException();
                return full;
            }).ToArray();
            return new Gallery(key, false, paths);
        }

        var art = Illustration(key) ?? throw new InvalidDataException("Missing approved product media.");
        var original = Path.Combine(AppContext.BaseDirectory, "art", art);
        using var bitmap = new Bitmap(original);
        var version = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(original)))[..12];
        var destination = Path.Combine(directory, "media", key, version);
        Directory.CreateDirectory(destination);
        var files = new string[3];
        for (int i = 0; i < files.Length; i++)
        {
            ct.ThrowIfCancellationRequested();
            var start = (int)Math.Round(i * bitmap.Width / 3d);
            var end = (int)Math.Round((i + 1) * bitmap.Width / 3d);
            using var slide = bitmap.Clone(new Rectangle(start, 0, end - start, bitmap.Height), PixelFormat.Format24bppRgb);
            files[i] = Path.Combine(destination, $"ai-{i + 1}.png");
            slide.Save(files[i], ImageFormat.Png);
        }
        return new Gallery(key, true, files);
    }
}
