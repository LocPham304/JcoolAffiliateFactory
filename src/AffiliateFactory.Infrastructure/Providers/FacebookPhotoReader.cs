using System.Security.Cryptography;
using System.Windows.Media.Imaging;
using AffiliateFactory.Core.Contracts;

namespace AffiliateFactory.Infrastructure.Providers;

public sealed class FacebookPhotoReader : IFacebookPhotoReader
{
    public FacebookPhoto Read(string path)
    {
        try
        {
            if (!Path.IsPathFullyQualified(path) || path.StartsWith(@"\\") ||
                new DriveInfo(Path.GetPathRoot(path)!).DriveType != DriveType.Fixed ||
                File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint)) throw new InvalidDataException();
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            if (stream.Length is < 1 or > 10_000_000) throw new InvalidDataException();
            var bytes = new byte[stream.Length];
            stream.ReadExactly(bytes);
            using var input = new MemoryStream(bytes, false);
            BitmapDecoder decoder = Path.GetExtension(path).ToLowerInvariant() switch
            {
                ".png" => new PngBitmapDecoder(input, BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.OnDemand),
                ".jpg" or ".jpeg" => new JpegBitmapDecoder(input, BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.OnDemand),
                _ => throw new InvalidDataException()
            };
            var frame = decoder.Frames.Single();
            if ((long)frame.PixelWidth * frame.PixelHeight > 24_000_000) throw new InvalidDataException();
            var stride = checked((frame.PixelWidth * frame.Format.BitsPerPixel + 7) / 8);
            frame.CopyPixels(new byte[checked(stride * frame.PixelHeight)], stride, 0);
            return new(bytes, decoder is PngBitmapDecoder ? "image/png" : "image/jpeg",
                Convert.ToHexString(SHA256.HashData(bytes)));
        }
        catch (Exception)
        {
            throw new InvalidDataException("Chọn tệp JPEG hoặc PNG hợp lệ trên ổ cục bộ, tối đa 10 MB và 24 megapixel.");
        }
    }
}
