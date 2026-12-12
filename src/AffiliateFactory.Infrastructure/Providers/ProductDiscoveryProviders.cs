using System.Globalization;
using System.Text;
using AffiliateFactory.Core.Contracts;
using AffiliateFactory.Core.Enums;
using AffiliateFactory.Core.Validation;

namespace AffiliateFactory.Infrastructure.Providers;

internal static class DiscoverySanitizer
{
    private static readonly char[] FormulaPrefixes = ['=', '+', '-', '@', '\t', '\r'];

    // Neutralizes CSV formula prefixes (never executes embedded formulas or scripts).
    public static string? SanitizeText(string? raw, List<string> warnings, string fieldLabel)
    {
        if (string.IsNullOrWhiteSpace(raw)) return null;
        var trimmed = raw.Trim();
        if (trimmed.Length > 0 && FormulaPrefixes.Contains(trimmed[0]))
        {
            // Keep negative numbers out of text fields; neutralize formula-like strings safely.
            warnings.Add($"Trường '{fieldLabel}' bắt đầu bằng ký tự công thức ('{trimmed[0]}') và đã được vô hiệu hóa an toàn.");
            trimmed = trimmed.TrimStart(FormulaPrefixes).Trim();
            return trimmed.Length == 0 ? null : trimmed;
        }
        return trimmed;
    }

    public static bool TryParseNonNegativeDecimal(string? raw, out decimal? value)
    {
        value = null;
        if (string.IsNullOrWhiteSpace(raw)) return true;
        var cleaned = raw.Trim()
            .Replace("₫", "", StringComparison.Ordinal)
            .Replace("đ", "", StringComparison.OrdinalIgnoreCase)
            .Replace("vnd", "", StringComparison.OrdinalIgnoreCase)
            .Replace(" ", "", StringComparison.Ordinal);

        // Support both 299000, 299,000, 299.000, and decimal percentages like 5.5
        if (cleaned.Contains(',') && cleaned.Contains('.'))
        {
            cleaned = cleaned.Replace(",", "", StringComparison.Ordinal);
        }
        else if (cleaned.Count(c => c == '.') > 1)
        {
            cleaned = cleaned.Replace(".", "", StringComparison.Ordinal);
        }
        else if (cleaned.Count(c => c == ',') > 1)
        {
            cleaned = cleaned.Replace(",", "", StringComparison.Ordinal);
        }
        else if (cleaned.Contains(',') && cleaned.Length - cleaned.LastIndexOf(',') == 4)
        {
            cleaned = cleaned.Replace(",", "", StringComparison.Ordinal);
        }
        else if (cleaned.Contains('.') && cleaned.Length - cleaned.LastIndexOf('.') == 4)
        {
            cleaned = cleaned.Replace(".", "", StringComparison.Ordinal);
        }
        else if (cleaned.Contains(','))
        {
            cleaned = cleaned.Replace(',', '.');
        }

        if (!decimal.TryParse(cleaned, NumberStyles.Number, CultureInfo.InvariantCulture, out var parsed) || parsed < 0)
            return false;

        value = parsed;
        return true;
    }

    public static DiscoveryRowResult ParseUrlRow(
        int rowNumber,
        string rawLine,
        string? explicitMarketplace,
        string sourceName,
        string? sourceReference)
    {
        var trimmed = rawLine.Trim();
        var allowOther = string.Equals(explicitMarketplace, "Other", StringComparison.OrdinalIgnoreCase);

        try
        {
            var (detectedMarket, key) = DomainValidation.ValidateSupportedProductUrl(trimmed, allowOther);
            var market = allowOther ? "Other" : detectedMarket;
            var warnings = new List<string> { "Chưa có tiêu đề/giá sản phẩm; cần bổ sung metadata trước khi đưa vào kho D03." };
            return new DiscoveryRowResult(
                RowNumber: rowNumber,
                IsValid: true,
                RawInput: trimmed,
                Marketplace: market,
                OriginalUrl: trimmed,
                CanonicalProductKey: key,
                ProductTitle: null,
                Description: null,
                Category: null,
                CurrentPriceVnd: null,
                OriginalPriceVnd: null,
                ShopName: null,
                Specifications: null,
                ImageReference: null,
                AffiliateUrl: null,
                CommissionRate: null,
                EstimatedCommissionVnd: null,
                SourceName: sourceName,
                SourceReference: sourceReference,
                VerifiedAtUtc: null,
                ErrorMessage: null,
                Warnings: warnings);
        }
        catch (InvalidDataException ex)
        {
            return new DiscoveryRowResult(
                RowNumber: rowNumber,
                IsValid: false,
                RawInput: trimmed,
                Marketplace: null,
                OriginalUrl: trimmed,
                CanonicalProductKey: null,
                ProductTitle: null,
                Description: null,
                Category: null,
                CurrentPriceVnd: null,
                OriginalPriceVnd: null,
                ShopName: null,
                Specifications: null,
                ImageReference: null,
                AffiliateUrl: null,
                CommissionRate: null,
                EstimatedCommissionVnd: null,
                SourceName: sourceName,
                SourceReference: sourceReference,
                VerifiedAtUtc: null,
                ErrorMessage: ex.Message,
                Warnings: []);
        }
    }
}

public sealed class ManualUrlDiscoveryProvider : IProductDiscoveryProvider
{
    public const string Id = "manual-url";
    public string ProviderId => Id;
    public string DisplayName => "Nhập URL thủ công (đơn / hàng loạt)";
    public DiscoverySourceKind SourceKind => DiscoverySourceKind.ManualUrl;

    public DiscoveryProviderCapabilities Capabilities { get; } = new(
        IsAvailable: true,
        SupportsSingleUrl: true,
        SupportsBulkUrls: true,
        SupportsCsvImport: false,
        SupportsClipboard: false,
        SupportsLiveMarketplaceApi: false,
        AvailabilityStatus: "SẴN SÀNG",
        StatusReason: "Hoạt động hoàn toàn cục bộ, hỗ trợ Shopee, TikTok Shop, Lazada và Other (khi chọn tường minh).");

    public Task<DiscoveryParseResult> DiscoverAsync(
        DiscoveryRequest request,
        IProgress<DiscoveryProgress>? progress = null,
        CancellationToken ct = default)
    {
        return Task.Run(() =>
        {
            ct.ThrowIfCancellationRequested();
            if (string.IsNullOrWhiteSpace(request.RawText))
            {
                return new DiscoveryParseResult(
                    ProviderId, DisplayName, SourceKind, request.SourceReference, [],
                    ["Chưa nhập URL sản phẩm nào."]);
            }

            var lines = request.RawText
                .Split(["\r\n", "\n", "\r"], StringSplitOptions.None)
                .Select(l => l.Trim())
                .Where(l => l.Length > 0)
                .ToArray();

            var rows = new List<DiscoveryRowResult>(lines.Length);
            for (int i = 0; i < lines.Length; i++)
            {
                ct.ThrowIfCancellationRequested();
                rows.Add(DiscoverySanitizer.ParseUrlRow(
                    i + 1, lines[i], request.ExplicitMarketplace, "ManualUrl", request.SourceReference ?? "BulkUrlPaste"));
                if ((i + 1) % 100 == 0 || i + 1 == lines.Length)
                    progress?.Report(new DiscoveryProgress(i + 1, lines.Length, $"Đang kiểm tra URL {i + 1}/{lines.Length}..."));
            }

            return new DiscoveryParseResult(ProviderId, DisplayName, SourceKind, request.SourceReference ?? "BulkUrlPaste", rows, []);
        }, ct);
    }
}

public sealed class ClipboardDiscoveryProvider : IProductDiscoveryProvider
{
    public const string Id = "clipboard-url";
    public string ProviderId => Id;
    public string DisplayName => "Dán URL từ Clipboard";
    public DiscoverySourceKind SourceKind => DiscoverySourceKind.Clipboard;

    public DiscoveryProviderCapabilities Capabilities { get; } = new(
        IsAvailable: true,
        SupportsSingleUrl: true,
        SupportsBulkUrls: true,
        SupportsCsvImport: false,
        SupportsClipboard: true,
        SupportsLiveMarketplaceApi: false,
        AvailabilityStatus: "SẴN SÀNG",
        StatusReason: "Đọc danh sách URL từ Clipboard cục bộ, không gọi mạng hay truy cập link tracking.");

    public Task<DiscoveryParseResult> DiscoverAsync(
        DiscoveryRequest request,
        IProgress<DiscoveryProgress>? progress = null,
        CancellationToken ct = default)
    {
        return Task.Run(() =>
        {
            ct.ThrowIfCancellationRequested();
            if (string.IsNullOrWhiteSpace(request.RawText))
            {
                return new DiscoveryParseResult(
                    ProviderId, DisplayName, SourceKind, "Clipboard", [],
                    ["Clipboard hiện không có văn bản URL nào."]);
            }

            var lines = request.RawText
                .Split(["\r\n", "\n", "\r"], StringSplitOptions.None)
                .Select(l => l.Trim())
                .Where(l => l.Length > 0)
                .ToArray();

            var rows = new List<DiscoveryRowResult>(lines.Length);
            for (int i = 0; i < lines.Length; i++)
            {
                ct.ThrowIfCancellationRequested();
                rows.Add(DiscoverySanitizer.ParseUrlRow(
                    i + 1, lines[i], request.ExplicitMarketplace, "Clipboard", request.SourceReference ?? "ClipboardImport"));
                if ((i + 1) % 100 == 0 || i + 1 == lines.Length)
                    progress?.Report(new DiscoveryProgress(i + 1, lines.Length, $"Đang đọc Clipboard {i + 1}/{lines.Length}..."));
            }

            return new DiscoveryParseResult(ProviderId, DisplayName, SourceKind, request.SourceReference ?? "ClipboardImport", rows, []);
        }, ct);
    }
}

public sealed class CsvDiscoveryProvider : IProductDiscoveryProvider
{
    public const string Id = "csv-import";
    public string ProviderId => Id;
    public string DisplayName => "Nhập tệp CSV (UTF-8 / UTF-8 BOM)";
    public DiscoverySourceKind SourceKind => DiscoverySourceKind.CsvFile;

    public DiscoveryProviderCapabilities Capabilities { get; } = new(
        IsAvailable: true,
        SupportsSingleUrl: false,
        SupportsBulkUrls: true,
        SupportsCsvImport: true,
        SupportsClipboard: false,
        SupportsLiveMarketplaceApi: false,
        AvailabilityStatus: "SẴN SÀNG",
        StatusReason: "Hỗ trợ UTF-8/UTF-8 BOM tiếng Việt, xử lý dấu ngoặc kép/dấu phẩy, vô hiệu hóa công thức và xử lý ≥ 1.000 dòng.");

    public Task<DiscoveryParseResult> DiscoverAsync(
        DiscoveryRequest request,
        IProgress<DiscoveryProgress>? progress = null,
        CancellationToken ct = default)
    {
        return Task.Run(() =>
        {
            ct.ThrowIfCancellationRequested();
            string csvText;
            string sourceRef;
            if (!string.IsNullOrWhiteSpace(request.FilePath))
            {
                if (!File.Exists(request.FilePath))
                {
                    return new DiscoveryParseResult(ProviderId, DisplayName, SourceKind, request.FilePath, [],
                        ["Không tìm thấy tệp CSV đã chọn."]);
                }
                csvText = File.ReadAllText(request.FilePath, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: false));
                sourceRef = Path.GetFileName(request.FilePath);
            }
            else if (!string.IsNullOrWhiteSpace(request.RawText))
            {
                csvText = request.RawText;
                sourceRef = request.SourceReference ?? "InlineCsv";
            }
            else
            {
                return new DiscoveryParseResult(ProviderId, DisplayName, SourceKind, null, [],
                    ["Chưa cung cấp tệp hoặc nội dung CSV."]);
            }

            // Strip UTF-8 BOM if present
            if (csvText.Length > 0 && csvText[0] == '\uFEFF')
                csvText = csvText[1..];

            var records = ParseRfc4180(csvText, ct);
            if (records.Count == 0)
            {
                return new DiscoveryParseResult(ProviderId, DisplayName, SourceKind, sourceRef, [],
                    ["Tệp CSV rỗng hoặc không có dòng tiêu đề."]);
            }

            var headerMap = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            var headers = records[0];
            for (int c = 0; c < headers.Count; c++)
            {
                var h = headers[c].Trim().TrimStart('\uFEFF');
                if (h.Length > 0 && !headerMap.ContainsKey(h))
                    headerMap[h] = c;
            }

            if (!headerMap.ContainsKey("ProductUrl"))
            {
                return new DiscoveryParseResult(ProviderId, DisplayName, SourceKind, sourceRef, [],
                    ["Tệp CSV thiếu cột bắt buộc 'ProductUrl'. Hãy tải tệp mẫu CSV chuẩn."]);
            }

            int totalDataRows = records.Count - 1;
            var rows = new List<DiscoveryRowResult>(totalDataRows);
            for (int r = 1; r < records.Count; r++)
            {
                ct.ThrowIfCancellationRequested();
                var cols = records[r];
                if (cols.All(string.IsNullOrWhiteSpace))
                    continue;

                rows.Add(ParseCsvDataRow(r + 1, cols, headerMap, request.ExplicitMarketplace, sourceRef));
                if (r % 100 == 0 || r == records.Count - 1)
                    progress?.Report(new DiscoveryProgress(r, totalDataRows, $"Đang phân tích CSV dòng {r}/{totalDataRows}..."));
            }

            return new DiscoveryParseResult(ProviderId, DisplayName, SourceKind, sourceRef, rows, []);
        }, ct);
    }

    private static DiscoveryRowResult ParseCsvDataRow(
        int rowNumber,
        List<string> cols,
        Dictionary<string, int> map,
        string? fallbackMarketplace,
        string defaultSourceRef)
    {
        string? Get(string name) => map.TryGetValue(name, out var idx) && idx < cols.Count ? cols[idx] : null;
        var warnings = new List<string>();
        var rawUrl = (Get("ProductUrl") ?? "").Trim();

        if (cols.Count > map.Count + 4)
            warnings.Add($"Dòng {rowNumber} có nhiều cột hơn tiêu đề ({cols.Count} cột); các cột thừa bị bỏ qua.");

        var explicitMarket = (Get("Marketplace") ?? fallbackMarketplace)?.Trim();
        var allowOther = string.Equals(explicitMarket, "Other", StringComparison.OrdinalIgnoreCase);

        if (string.IsNullOrWhiteSpace(rawUrl))
        {
            return InvalidRow(rowNumber, string.Join(",", cols), "Thiếu ProductUrl bắt buộc.", defaultSourceRef);
        }

        string detectedMarket;
        string canonicalKey;
        try
        {
            (detectedMarket, canonicalKey) = DomainValidation.ValidateSupportedProductUrl(rawUrl, allowOther);
        }
        catch (InvalidDataException ex)
        {
            return InvalidRow(rowNumber, rawUrl, ex.Message, defaultSourceRef);
        }

        var marketplace = allowOther ? "Other" : detectedMarket;
        var title = DiscoverySanitizer.SanitizeText(Get("ProductTitle"), warnings, "ProductTitle");
        var desc = DiscoverySanitizer.SanitizeText(Get("Description"), warnings, "Description");
        var category = DiscoverySanitizer.SanitizeText(Get("Category"), warnings, "Category");
        var shop = DiscoverySanitizer.SanitizeText(Get("ShopName"), warnings, "ShopName");
        var specs = DiscoverySanitizer.SanitizeText(Get("Specifications"), warnings, "Specifications");
        var sourceName = DiscoverySanitizer.SanitizeText(Get("SourceName"), warnings, "SourceName") ?? "CsvImport";
        var sourceRef = DiscoverySanitizer.SanitizeText(Get("SourceReference"), warnings, "SourceReference") ?? defaultSourceRef;

        if (!DiscoverySanitizer.TryParseNonNegativeDecimal(Get("CurrentPriceVnd"), out var currentPrice))
            return InvalidRow(rowNumber, rawUrl, $"Giá hiện tại (CurrentPriceVnd) không hợp lệ: '{Get("CurrentPriceVnd")}'.", sourceRef);

        if (!DiscoverySanitizer.TryParseNonNegativeDecimal(Get("OriginalPriceVnd"), out var originalPrice))
            return InvalidRow(rowNumber, rawUrl, $"Giá gốc (OriginalPriceVnd) không hợp lệ: '{Get("OriginalPriceVnd")}'.", sourceRef);

        if (!DiscoverySanitizer.TryParseNonNegativeDecimal(Get("CommissionRate"), out var commRate))
            return InvalidRow(rowNumber, rawUrl, $"Tỷ lệ hoa hồng (CommissionRate) không hợp lệ: '{Get("CommissionRate")}'.", sourceRef);
        if (commRate is > 100m)
            return InvalidRow(rowNumber, rawUrl, "Tỷ lệ hoa hồng (CommissionRate) phải trong khoảng 0 đến 100.", sourceRef);

        if (!DiscoverySanitizer.TryParseNonNegativeDecimal(Get("EstimatedCommissionVnd"), out var estComm))
            return InvalidRow(rowNumber, rawUrl, $"Hoa hồng ước tính (EstimatedCommissionVnd) không hợp lệ: '{Get("EstimatedCommissionVnd")}'.", sourceRef);

        string? imageRef = null;
        var rawImage = Get("ImageUrl")?.Trim();
        if (!string.IsNullOrWhiteSpace(rawImage))
        {
            try
            {
                DomainValidation.ValidateHttpsUri(rawImage);
                imageRef = rawImage;
            }
            catch (InvalidDataException)
            {
                warnings.Add("ImageUrl không phải HTTPS hợp lệ nên bị bỏ qua (giữ trống, không tự tải ảnh).");
            }
        }

        string? affiliateUrl = null;
        var rawAff = Get("AffiliateUrl")?.Trim();
        if (!string.IsNullOrWhiteSpace(rawAff))
        {
            try
            {
                // Preserve exact affiliate URL & attribution parameters without visiting it.
                affiliateUrl = DomainValidation.ValidateConvertedAffiliateUrl(rawAff, rawUrl);
                warnings.Add("Liên kết Affiliate từ CSV sẽ giữ trạng thái MANUAL ONLY / QUẢNG BÁ CÔNG KHAI: BLOCKED cho tới khi xác nhận.");
            }
            catch (InvalidDataException ex)
            {
                return InvalidRow(rowNumber, rawUrl, $"AffiliateUrl không hợp lệ: {ex.Message}", sourceRef);
            }
        }

        DateTimeOffset? verifiedUtc = null;
        var rawVer = Get("VerifiedAtUtc")?.Trim();
        if (!string.IsNullOrWhiteSpace(rawVer))
        {
            if (DateTimeOffset.TryParse(rawVer, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var dt))
                verifiedUtc = dt.ToUniversalTime();
            else
                warnings.Add($"VerifiedAtUtc ('{rawVer}') không đúng định dạng ISO-8601 nên bỏ qua.");
        }

        if (string.IsNullOrWhiteSpace(title))
            warnings.Add("Thiếu tiêu đề sản phẩm (ProductTitle); cần bổ sung trước khi đưa vào kho D03.");

        return new DiscoveryRowResult(
            RowNumber: rowNumber,
            IsValid: true,
            RawInput: rawUrl,
            Marketplace: marketplace,
            OriginalUrl: rawUrl,
            CanonicalProductKey: canonicalKey,
            ProductTitle: title,
            Description: desc,
            Category: category,
            CurrentPriceVnd: currentPrice,
            OriginalPriceVnd: originalPrice,
            ShopName: shop,
            Specifications: specs,
            ImageReference: imageRef,
            AffiliateUrl: affiliateUrl,
            CommissionRate: commRate,
            EstimatedCommissionVnd: estComm,
            SourceName: sourceName,
            SourceReference: sourceRef,
            VerifiedAtUtc: verifiedUtc,
            ErrorMessage: null,
            Warnings: warnings);
    }

    private static DiscoveryRowResult InvalidRow(int rowNumber, string raw, string error, string? sourceRef) => new(
        RowNumber: rowNumber,
        IsValid: false,
        RawInput: raw,
        Marketplace: null,
        OriginalUrl: raw,
        CanonicalProductKey: null,
        ProductTitle: null,
        Description: null,
        Category: null,
        CurrentPriceVnd: null,
        OriginalPriceVnd: null,
        ShopName: null,
        Specifications: null,
        ImageReference: null,
        AffiliateUrl: null,
        CommissionRate: null,
        EstimatedCommissionVnd: null,
        SourceName: "CsvImport",
        SourceReference: sourceRef,
        VerifiedAtUtc: null,
        ErrorMessage: error,
        Warnings: []);

    // Strict RFC 4180 parser handling quoted commas, escaped quotes (""), and embedded newlines.
    private static List<List<string>> ParseRfc4180(string text, CancellationToken ct)
    {
        var records = new List<List<string>>();
        var row = new List<string>();
        var field = new StringBuilder();
        bool inQuotes = false;

        for (int i = 0; i < text.Length; i++)
        {
            if (i % 4096 == 0) ct.ThrowIfCancellationRequested();
            char ch = text[i];

            if (inQuotes)
            {
                if (ch == '"')
                {
                    if (i + 1 < text.Length && text[i + 1] == '"')
                    {
                        field.Append('"');
                        i++;
                    }
                    else
                    {
                        inQuotes = false;
                    }
                }
                else
                {
                    field.Append(ch);
                }
            }
            else
            {
                if (ch == '"' && field.Length == 0)
                {
                    inQuotes = true;
                }
                else if (ch == ',')
                {
                    row.Add(field.ToString());
                    field.Clear();
                }
                else if (ch == '\r')
                {
                    if (i + 1 < text.Length && text[i + 1] == '\n') i++;
                    row.Add(field.ToString());
                    field.Clear();
                    records.Add(row);
                    row = [];
                }
                else if (ch == '\n')
                {
                    row.Add(field.ToString());
                    field.Clear();
                    records.Add(row);
                    row = [];
                }
                else
                {
                    field.Append(ch);
                }
            }
        }

        if (field.Length > 0 || row.Count > 0)
        {
            row.Add(field.ToString());
            records.Add(row);
        }

        return records;
    }
}

// Explicit extension points for future authorized marketplace APIs — strictly unavailable without partner credentials.
public sealed class UnavailableMarketplaceApiProvider(
    string providerId,
    string displayName,
    string statusReason) : IProductDiscoveryProvider
{
    public string ProviderId => providerId;
    public string DisplayName => displayName;
    public DiscoverySourceKind SourceKind => DiscoverySourceKind.MarketplaceApi;

    public DiscoveryProviderCapabilities Capabilities { get; } = new(
        IsAvailable: false,
        SupportsSingleUrl: false,
        SupportsBulkUrls: false,
        SupportsCsvImport: false,
        SupportsClipboard: false,
        SupportsLiveMarketplaceApi: false,
        AvailabilityStatus: "CHƯA CẤP QUYỀN / KHÔNG KHẢ DỤNG",
        StatusReason: statusReason);

    public Task<DiscoveryParseResult> DiscoverAsync(
        DiscoveryRequest request,
        IProgress<DiscoveryProgress>? progress = null,
        CancellationToken ct = default) =>
        Task.FromResult(new DiscoveryParseResult(
            ProviderId, DisplayName, SourceKind, request.SourceReference, [],
            [$"{DisplayName} hiện chưa khả dụng: {Capabilities.StatusReason}"]));
}
