using AffiliateFactory.Core.Contracts;
using AffiliateFactory.Core.Entities;
using AffiliateFactory.Core.Enums;
using AffiliateFactory.Core.Validation;

namespace AffiliateFactory.Application.Services;

public sealed record ProductUpsertRequest(
    string? Id,
    string SourceUrl,
    string? ExplicitMarketplace,
    string? Title,
    string? Description,
    string? Category,
    decimal? CurrentPriceVnd,
    decimal? OriginalPriceVnd,
    string? ShopName,
    string? ImageUrl,
    IReadOnlyList<string>? LocalImagePaths,
    string? Specifications,
    string? Notes,
    string MetadataSource = "OperatorManual",
    bool MarkVerified = false);

public sealed record CatalogProductItem(
    Product Product,
    IReadOnlyList<AffiliateLink> ActiveLinks,
    decimal? BestEstimatedCommissionVnd,
    EligibilityStatus BestEligibilityStatus)
{
    public bool HasAffiliateLink => ActiveLinks.Count > 0;
    public int AffiliateLinkCount => ActiveLinks.Count;
    public string? PrimaryThumbnailPath =>
        Product.LocalImagePaths?.FirstOrDefault(File.Exists) ?? Product.ImageUrl;
}

public sealed record CatalogSummaryMetrics(
    int TotalActiveProducts,
    int ProductsWithAffiliateLinks,
    int ProductsWithoutAffiliateLinks,
    int ArchivedProducts,
    int TotalActiveAffiliateLinks);

public sealed class ProductService(
    IAppRepository repository,
    IProductImageStorage imageStorage,
    ISensitiveDataRedactor redactor,
    TimeProvider clock)
{
    public event EventHandler? CatalogChanged;

    public void NotifyCatalogChanged() => CatalogChanged?.Invoke(this, EventArgs.Empty);

    public async Task<Product> CreateProductAsync(ProductUpsertRequest request, CancellationToken ct = default)
    {
        var allowOther = string.Equals(request.ExplicitMarketplace, "Other", StringComparison.OrdinalIgnoreCase);
        var (detectedMarket, productKey) = DomainValidation.ValidateSupportedProductUrl(request.SourceUrl, allowOther);
        ValidatePricingAndMedia(request);

        var trimmedUrl = request.SourceUrl.Trim();
        var existingByKey = await repository.GetProductByKeyAsync(productKey, ct);
        if (existingByKey != null)
            throw new InvalidOperationException($"Sản phẩm trùng mã khóa ({productKey}) đã tồn tại trong kho.");

        var existingByUrl = await repository.GetProductBySourceUrlAsync(trimmedUrl, ct);
        if (existingByUrl != null)
            throw new InvalidOperationException("URL sản phẩm gốc này đã tồn tại trong kho.");

        var now = clock.GetUtcNow();
        var product = new Product(
            Id: string.IsNullOrWhiteSpace(request.Id) ? Guid.NewGuid().ToString("N") : request.Id,
            ProductKey: productKey,
            Marketplace: allowOther ? "Other" : detectedMarket,
            SourceUrl: trimmedUrl,
            Title: CleanOptional(request.Title),
            Category: CleanOptional(request.Category),
            ImageUrl: CleanOptional(request.ImageUrl),
            MetadataStatus: request.MarkVerified ? MetadataStatus.ManualVerified : MetadataStatus.Unverified,
            Notes: CleanOptional(request.Notes),
            CreatedUtc: now,
            UpdatedUtc: now,
            Description: CleanOptional(request.Description),
            CurrentPriceVnd: request.CurrentPriceVnd,
            OriginalPriceVnd: request.OriginalPriceVnd,
            ShopName: CleanOptional(request.ShopName),
            Specifications: CleanOptional(request.Specifications),
            LocalImagePaths: request.LocalImagePaths?.Where(p => !string.IsNullOrWhiteSpace(p)).Distinct(StringComparer.OrdinalIgnoreCase).ToArray(),
            MetadataSource: string.IsNullOrWhiteSpace(request.MetadataSource) ? "OperatorManual" : request.MetadataSource.Trim(),
            LastVerifiedUtc: request.MarkVerified ? now : null,
            IsArchived: false);

        await repository.UpsertProductAsync(product, ct);
        await LogAsync("PRODUCT_CREATED", $"Đã thêm sản phẩm {product.Marketplace} ({product.ProductKey}): {product.Title ?? "(chưa rõ tiêu đề)"}.", ct);
        CatalogChanged?.Invoke(this, EventArgs.Empty);
        return product;
    }

    public async Task<Product> UpdateProductAsync(ProductUpsertRequest request, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(request.Id))
            throw new InvalidDataException("Thiếu mã sản phẩm cần cập nhật.");

        var existing = await repository.GetProductByIdAsync(request.Id, ct)
            ?? throw new InvalidOperationException("Không tìm thấy sản phẩm trong kho.");

        var allowOther = string.Equals(request.ExplicitMarketplace, "Other", StringComparison.OrdinalIgnoreCase);
        var (detectedMarket, productKey) = DomainValidation.ValidateSupportedProductUrl(request.SourceUrl, allowOther);
        ValidatePricingAndMedia(request);

        var trimmedUrl = request.SourceUrl.Trim();
        var dupKey = await repository.GetProductByKeyAsync(productKey, ct);
        if (dupKey != null && dupKey.Id != existing.Id)
            throw new InvalidOperationException($"Mã sản phẩm ({productKey}) đã thuộc về một bản ghi khác.");

        var dupUrl = await repository.GetProductBySourceUrlAsync(trimmedUrl, ct);
        if (dupUrl != null && dupUrl.Id != existing.Id)
            throw new InvalidOperationException("URL sản phẩm gốc đã thuộc về một bản ghi khác.");

        var now = clock.GetUtcNow();
        var updated = existing with
        {
            ProductKey = productKey,
            Marketplace = allowOther ? "Other" : detectedMarket,
            SourceUrl = trimmedUrl,
            Title = CleanOptional(request.Title),
            Description = CleanOptional(request.Description),
            Category = CleanOptional(request.Category),
            CurrentPriceVnd = request.CurrentPriceVnd,
            OriginalPriceVnd = request.OriginalPriceVnd,
            ShopName = CleanOptional(request.ShopName),
            ImageUrl = CleanOptional(request.ImageUrl),
            LocalImagePaths = request.LocalImagePaths?.Where(p => !string.IsNullOrWhiteSpace(p)).Distinct(StringComparer.OrdinalIgnoreCase).ToArray(),
            Specifications = CleanOptional(request.Specifications),
            Notes = CleanOptional(request.Notes),
            MetadataSource = string.IsNullOrWhiteSpace(request.MetadataSource) ? existing.MetadataSource : request.MetadataSource.Trim(),
            MetadataStatus = request.MarkVerified ? MetadataStatus.ManualVerified : existing.MetadataStatus,
            LastVerifiedUtc = request.MarkVerified ? now : existing.LastVerifiedUtc,
            UpdatedUtc = now
        };

        await repository.UpsertProductAsync(updated, ct);
        await LogAsync("PRODUCT_UPDATED", $"Đã cập nhật sản phẩm {updated.ProductKey}: {updated.Title ?? "(chưa rõ tiêu đề)"}.", ct);
        CatalogChanged?.Invoke(this, EventArgs.Empty);
        return updated;
    }

    public async Task<Product> SetArchivedAsync(string productId, bool archived, CancellationToken ct = default)
    {
        var existing = await repository.GetProductByIdAsync(productId, ct)
            ?? throw new InvalidOperationException("Không tìm thấy sản phẩm.");
        var updated = existing with { IsArchived = archived, UpdatedUtc = clock.GetUtcNow() };
        await repository.UpsertProductAsync(updated, ct);
        await LogAsync(archived ? "PRODUCT_ARCHIVED" : "PRODUCT_RESTORED",
            archived ? $"Đã lưu trữ sản phẩm {updated.ProductKey}." : $"Đã khôi phục sản phẩm {updated.ProductKey}.", ct);
        CatalogChanged?.Invoke(this, EventArgs.Empty);
        return updated;
    }

    public async Task DeleteProductAsync(string productId, CancellationToken ct = default)
    {
        var existing = await repository.GetProductByIdAsync(productId, ct);
        if (existing == null) return;

        if (existing.LocalImagePaths != null)
        {
            foreach (var img in existing.LocalImagePaths)
                imageStorage.DeleteImageFile(img);
        }

        await repository.DeleteProductAsync(productId, ct);
        await LogAsync("PRODUCT_DELETED", $"Đã xóa sản phẩm {existing.ProductKey} khỏi kho cục bộ.", ct);
        CatalogChanged?.Invoke(this, EventArgs.Empty);
    }

    public Task<string> ImportLocalImageAsync(string productId, string sourceFilePath, CancellationToken ct = default) =>
        imageStorage.ImportLocalImageAsync(productId, sourceFilePath, ct);

    public void RemoveLocalImageFile(string storedPath) =>
        imageStorage.DeleteImageFile(storedPath);

    public async Task<IReadOnlyList<CatalogProductItem>> QueryProductsAsync(
        string? search = null,
        string? marketplace = null,
        string? category = null,
        bool? hasAffiliateLink = null,
        bool includeArchived = false,
        ProductSortBy sortBy = ProductSortBy.CreatedDesc,
        CancellationToken ct = default)
    {
        var products = await repository.GetProductsAsync(includeArchived, ct);
        var links = await repository.GetAllAffiliateLinksAsync(includeArchived: false, ct);
        var linksByProduct = links.GroupBy(l => l.ProductId).ToDictionary(g => g.Key, g => (IReadOnlyList<AffiliateLink>)g.ToArray());

        var items = products.Select(p =>
        {
            var activeLinks = linksByProduct.GetValueOrDefault(p.Id) ?? [];
            var bestEstimate = ComputeBestEstimatedCommission(p, activeLinks);
            var bestEligibility = activeLinks.Count == 0
                ? EligibilityStatus.Blocked
                : activeLinks.Any(l => l.EligibilityStatus == EligibilityStatus.Confirmed)
                    ? EligibilityStatus.Confirmed
                    : activeLinks.Any(l => l.EligibilityStatus == EligibilityStatus.Unverified)
                        ? EligibilityStatus.Unverified
                        : EligibilityStatus.Blocked;
            return new CatalogProductItem(p, activeLinks, bestEstimate, bestEligibility);
        });

        if (!string.IsNullOrWhiteSpace(marketplace) && marketplace != "Tất cả sàn")
            items = items.Where(x => string.Equals(x.Product.Marketplace, marketplace, StringComparison.OrdinalIgnoreCase));

        if (!string.IsNullOrWhiteSpace(category) && category != "Tất cả danh mục")
            items = items.Where(x => string.Equals(x.Product.Category, category, StringComparison.OrdinalIgnoreCase));

        if (hasAffiliateLink.HasValue)
            items = items.Where(x => x.HasAffiliateLink == hasAffiliateLink.Value);

        if (!string.IsNullOrWhiteSpace(search))
        {
            var q = search.Trim();
            items = items.Where(x =>
                (x.Product.Title?.Contains(q, StringComparison.OrdinalIgnoreCase) ?? false) ||
                (x.Product.Description?.Contains(q, StringComparison.OrdinalIgnoreCase) ?? false) ||
                (x.Product.ShopName?.Contains(q, StringComparison.OrdinalIgnoreCase) ?? false) ||
                (x.Product.Category?.Contains(q, StringComparison.OrdinalIgnoreCase) ?? false) ||
                x.Product.ProductKey.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                x.Product.SourceUrl.Contains(q, StringComparison.OrdinalIgnoreCase));
        }

        items = sortBy switch
        {
            ProductSortBy.PriceAsc => items.OrderBy(x => x.Product.CurrentPriceVnd ?? decimal.MaxValue).ThenByDescending(x => x.Product.CreatedUtc),
            ProductSortBy.PriceDesc => items.OrderByDescending(x => x.Product.CurrentPriceVnd ?? -1m).ThenByDescending(x => x.Product.CreatedUtc),
            ProductSortBy.EstimatedCommissionDesc => items.OrderByDescending(x => x.BestEstimatedCommissionVnd ?? -1m).ThenByDescending(x => x.Product.CreatedUtc),
            _ => items.OrderByDescending(x => x.Product.CreatedUtc)
        };

        return items.ToArray();
    }

    public async Task<IReadOnlyList<string>> GetDistinctCategoriesAsync(CancellationToken ct = default)
    {
        var all = await repository.GetProductsAsync(includeArchived: true, ct);
        return all.Select(p => p.Category)
            .Where(c => !string.IsNullOrWhiteSpace(c))
            .Select(c => c!.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(c => c, StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

    public async Task<CatalogSummaryMetrics> GetSummaryMetricsAsync(CancellationToken ct = default)
    {
        var allProducts = await repository.GetProductsAsync(includeArchived: true, ct);
        var activeLinks = await repository.GetAllAffiliateLinksAsync(includeArchived: false, ct);
        var productIdsWithLinks = activeLinks.Select(l => l.ProductId).ToHashSet(StringComparer.Ordinal);

        var activeProducts = allProducts.Where(p => !p.IsArchived).ToArray();
        var withLinks = activeProducts.Count(p => productIdsWithLinks.Contains(p.Id));
        var archived = allProducts.Count - activeProducts.Length;

        return new CatalogSummaryMetrics(
            TotalActiveProducts: activeProducts.Length,
            ProductsWithAffiliateLinks: withLinks,
            ProductsWithoutAffiliateLinks: activeProducts.Length - withLinks,
            ArchivedProducts: archived,
            TotalActiveAffiliateLinks: activeLinks.Count);
    }

    private static decimal? ComputeBestEstimatedCommission(Product product, IReadOnlyList<AffiliateLink> links)
    {
        decimal? best = null;
        foreach (var link in links)
        {
            var calc = DomainValidation.CalculateCommission(product.CurrentPriceVnd, link.CommissionPercent, link.EstimatedCommissionVnd);
            var candidate = calc.ProviderReportedEstimatedVnd ?? calc.EstimatedGrossCommissionVnd;
            if (candidate is { } val && (best == null || val > best.Value))
                best = val;
        }
        return best;
    }

    private static void ValidatePricingAndMedia(ProductUpsertRequest request)
    {
        if (request.CurrentPriceVnd < 0)
            throw new InvalidDataException("Giá hiện tại (VND) không được âm.");
        if (request.OriginalPriceVnd < 0)
            throw new InvalidDataException("Giá gốc (VND) không được âm.");
        if (!string.IsNullOrWhiteSpace(request.ImageUrl))
            DomainValidation.ValidateWebUri(request.ImageUrl, allowHttp: false);
    }

    private static string? CleanOptional(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private Task LogAsync(string eventId, string message, CancellationToken ct) =>
        repository.InsertActivityLogAsync(new ActivityLogEntry(
            Guid.NewGuid().ToString("N"),
            eventId,
            null,
            "Information",
            "Products",
            redactor.Redact(message),
            "OK",
            clock.GetUtcNow()), ct);
}
