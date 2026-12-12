using System.Text.RegularExpressions;
using AffiliateFactory.Core.Contracts;

namespace AffiliateFactory.Infrastructure.Security;

// Stores operator-provided local product images under LocalAppData. Validates extension, magic bytes and 5 MB max size.
public sealed class LocalProductImageStorage(string productsMediaRoot) : IProductImageStorage
{
    public const long MaxImageSizeBytes = 5 * 1024 * 1024;
    private static readonly HashSet<string> AllowedExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".png", ".jpg", ".jpeg", ".webp"
    };

    public string ImagesRootDirectory => productsMediaRoot;

    public async Task<string> ImportLocalImageAsync(string productId, string sourceFilePath, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(productId) || !Regex.IsMatch(productId, @"\A[a-zA-Z0-9_-]{1,64}\z"))
            throw new InvalidDataException("Mã sản phẩm không hợp lệ cho thư mục ảnh.");
        if (string.IsNullOrWhiteSpace(sourceFilePath) || !File.Exists(sourceFilePath))
            throw new FileNotFoundException("Không tìm thấy tệp ảnh được chọn.");

        var ext = Path.GetExtension(sourceFilePath);
        if (!AllowedExtensions.Contains(ext))
            throw new InvalidDataException("Chỉ hỗ trợ định dạng ảnh PNG, JPG, JPEG hoặc WEBP.");

        var info = new FileInfo(sourceFilePath);
        if (info.Length <= 0 || info.Length > MaxImageSizeBytes)
            throw new InvalidDataException("Kích thước tệp ảnh phải lớn hơn 0 và không vượt quá 5 MB.");

        var header = new byte[12];
        await using (var probe = File.OpenRead(sourceFilePath))
        {
            var read = await probe.ReadAsync(header.AsMemory(0, header.Length), ct);
            if (!IsValidImageHeader(header.AsSpan(0, read), ext))
                throw new InvalidDataException("Nội dung tệp không khớp định dạng ảnh hợp lệ.");
        }

        var folder = Path.Combine(productsMediaRoot, productId);
        Directory.CreateDirectory(folder);

        var fileName = $"{Guid.NewGuid():N}{ext.ToLowerInvariant()}";
        var destination = Path.Combine(folder, fileName);

        await using var input = File.OpenRead(sourceFilePath);
        await using var output = File.Create(destination);
        await input.CopyToAsync(output, ct);
        return destination;
    }

    public void DeleteImageFile(string storedFilePath)
    {
        if (string.IsNullOrWhiteSpace(storedFilePath)) return;
        var fullRoot = Path.GetFullPath(productsMediaRoot);
        var fullTarget = Path.GetFullPath(storedFilePath);
        if (!fullTarget.StartsWith(fullRoot, StringComparison.OrdinalIgnoreCase))
            return;
        if (File.Exists(fullTarget))
            File.Delete(fullTarget);
    }

    private static bool IsValidImageHeader(ReadOnlySpan<byte> bytes, string ext)
    {
        if (ext.Equals(".png", StringComparison.OrdinalIgnoreCase))
            return bytes.Length >= 8 && bytes[0] == 0x89 && bytes[1] == 0x50 && bytes[2] == 0x4E && bytes[3] == 0x47;
        if (ext.Equals(".jpg", StringComparison.OrdinalIgnoreCase) || ext.Equals(".jpeg", StringComparison.OrdinalIgnoreCase))
            return bytes.Length >= 3 && bytes[0] == 0xFF && bytes[1] == 0xD8 && bytes[2] == 0xFF;
        if (ext.Equals(".webp", StringComparison.OrdinalIgnoreCase))
            return bytes.Length >= 12 &&
                   bytes[0] == (byte)'R' && bytes[1] == (byte)'I' && bytes[2] == (byte)'F' && bytes[3] == (byte)'F' &&
                   bytes[8] == (byte)'W' && bytes[9] == (byte)'E' && bytes[10] == (byte)'B' && bytes[11] == (byte)'P';
        return false;
    }
}
