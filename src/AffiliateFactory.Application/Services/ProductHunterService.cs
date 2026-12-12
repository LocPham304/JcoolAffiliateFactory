using System.Text;
using AffiliateFactory.Core.Contracts;
using AffiliateFactory.Core.Entities;
using AffiliateFactory.Core.Enums;
using AffiliateFactory.Core.Validation;

namespace AffiliateFactory.Application.Services;

public sealed record DiscoveryProviderStatus(
    string ProviderId,
    string DisplayName,
    DiscoverySourceKind SourceKind,
    DiscoveryProviderCapabilities Capabilities);

public sealed record DiscoveryPreviewRow(
    DiscoveryRowResult Row,
    bool IsDuplicateInBatch,
    bool IsDuplicateInCatalog,
    bool IsDuplicateInCandidates,
    string? MatchedProductId,
    string? MatchedProductTitle,
    string? MatchedCandidateId,
    CandidateStatus ProjectedStatus)
{
    public bool IsDuplicate => IsDuplicateInBatch || IsDuplicateInCatalog || IsDuplicateInCandidates;
    public bool CanImport => Row.IsValid && !IsDuplicateInBatch;
    public string StatusSummary => !Row.IsValid
        ? $"Lỗi: {Row.ErrorMessage}"
        : IsDuplicateInCatalog
            ? $"Trùng D03 ({MatchedProductTitle ?? MatchedProductId})"
            : IsDuplicateInCandidates
                ? "Trùng ứng viên đã lưu"
                : IsDuplicateInBatch
                    ? "Trùng trong cùng lô nhập"
                    : ProjectedStatus == CandidateStatus.NeedsMetadata
                        ? "Hợp lệ (cần bổ sung tiêu đề)"
                        : "Hợp lệ · Sẵn sàng duyệt";
}

public sealed record DiscoveryPreviewResult(
    string ProviderId,
    string ProviderDisplayName,
    DiscoverySourceKind SourceKind,
    string? SourceReference,
    IReadOnlyList<DiscoveryPreviewRow> Rows,
    IReadOnlyList<string> Errors)
{
    public int TotalRows => Rows.Count;
    public int ValidUniqueRows => Rows.Count(r => r.Row.IsValid && !r.IsDuplicate);
    public int DuplicateRows => Rows.Count(r => r.Row.IsValid && r.IsDuplicate);
    public int InvalidRows => Rows.Count(r => !r.Row.IsValid);
}

public sealed record CandidateImportCommitResult(
    DiscoveryBatch Batch,
    int SavedCandidates,
    int SavedDuplicates,
    int SkippedInvalidOrInBatchDuplicates);

public sealed record CandidateViewItem(
    ProductCandidate Candidate,
    Product? MatchedDuplicateProduct,
    Product? ImportedProduct)
{
    public bool IsDuplicate => Candidate.CandidateStatus == CandidateStatus.Duplicate || Candidate.DuplicateProductId != null || Candidate.DuplicateCandidateId != null;
    public bool CanPromote =>
        Candidate.CandidateStatus is CandidateStatus.New or CandidateStatus.ReadyForReview or CandidateStatus.NeedsMetadata &&
        !string.IsNullOrWhiteSpace(Candidate.ProductTitle) &&
        Candidate.ImportedProductId == null &&
        Candidate.DuplicateProductId == null;
}

public sealed record CandidateEditRequest(
    string CandidateId,
    string? ProductTitle,
    string? Description,
    string? Category,
    decimal? CurrentPriceVnd,
    decimal? OriginalPriceVnd,
    string? ShopName,
    string? Specifications,
    string? ImageReference,
    string? AffiliateUrl,
    decimal? CommissionRate,
    decimal? EstimatedCommissionVnd,
    bool MarkVerified);

public sealed record BulkPromotionResult(
    int PromotedCount,
    int AffiliateLinksCreatedCount,
    int SkippedCount,
    IReadOnlyList<string> PromotedProductIds,
    IReadOnlyList<string> SkippedReasons);

public sealed record DiscoverySummaryMetrics(
    int TotalActiveCandidates,
    int AwaitingReviewCount,
    int NeedsMetadataCount,
    int DuplicateCount,
    int ImportedCount,
    int RejectedCount,
    int ArchivedCount);

public sealed class ProductHunterService(
    IEnumerable<IProductDiscoveryProvider> providers,
    IAppRepository repository,
    IAffiliateProvider affiliateProvider,
    ProductService productService,
    AffiliateLinkService affiliateLinkService,
    ISensitiveDataRedactor redactor,
    TimeProvider clock)
{
    private readonly Dictionary<string, IProductDiscoveryProvider> providerMap =
        providers.ToDictionary(p => p.ProviderId, StringComparer.OrdinalIgnoreCase);

    public event EventHandler? CandidatesChanged;

    public IReadOnlyList<DiscoveryProviderStatus> GetProviderStatuses() =>
        providerMap.Values
            .Select(p => new DiscoveryProviderStatus(p.ProviderId, p.DisplayName, p.SourceKind, p.Capabilities))
            .OrderByDescending(p => p.Capabilities.IsAvailable)
            .ThenBy(p => p.DisplayName, StringComparer.Ordinal)
            .ToArray();

    public static string BuildCsvTemplateUtf8Content()
    {
        var sb = new StringBuilder();
        sb.AppendLine("ProductUrl,Marketplace,ProductTitle,Description,Category,CurrentPriceVnd,OriginalPriceVnd,ShopName,Specifications,ImageUrl,AffiliateUrl,CommissionRate,EstimatedCommissionVnd,SourceName,SourceReference,VerifiedAtUtc");
        sb.AppendLine("\"https://shopee.vn/Gia-do-dien-thoai-ban-lam-viec-i.11223344.55667788\",Shopee,\"Giá đỡ điện thoại để bàn hợp kim\",\"Giá đỡ gấp gọn cho bàn làm việc, mẫu kiểm thử CSV.\",\"Phụ kiện công nghệ\",89000,129000,\"Phụ kiện Demo\",\"Hợp kim nhôm, góc nghiêng điều chỉnh\",,,5.5,4895,\"CsvTemplate\",\"t07-template\",2026-12-12T10:00:00Z");
        sb.AppendLine("\"https://www.lazada.vn/products/hop-dung-cap-sac-gon-gang-i2458891234-s11928374650.html\",Lazada,\"Hộp đựng cáp sạc để bàn\",\"Hộp nhựa gọn gàng đựng củ sạc và dây cáp.\",\"Đồ gia dụng\",65000,,\"Gia dụng Demo\",\"Nhựa PP, nắp đậy\",,,,,\"CsvTemplate\",\"t07-template\",");
        return sb.ToString();
    }

    public async Task<DiscoveryPreviewResult> PreviewDiscoveryAsync(
        string providerId,
        DiscoveryRequest request,
        IProgress<DiscoveryProgress>? progress = null,
        CancellationToken ct = default)
    {
        if (!providerMap.TryGetValue(providerId, out var provider))
            throw new InvalidOperationException($"Không tìm thấy nguồn khám phá '{providerId}'.");

        var parsed = await provider.DiscoverAsync(request, progress, ct);
        if (parsed.Errors.Count > 0 && parsed.Rows.Count == 0)
        {
            return new DiscoveryPreviewResult(
                parsed.ProviderId, parsed.ProviderDisplayName, parsed.SourceKind, parsed.SourceReference, [], parsed.Errors);
        }

        // Load existing D03 products & active candidates once for O(1) duplicate checks (supports 1,000+ rows cleanly)
        var existingProducts = await repository.GetProductsAsync(includeArchived: true, ct);
        var productsByKey = new Dictionary<string, Product>(StringComparer.OrdinalIgnoreCase);
        var productsByUrl = new Dictionary<string, Product>(StringComparer.OrdinalIgnoreCase);
        foreach (var p in existingProducts)
        {
            productsByKey.TryAdd(p.ProductKey, p);
            productsByUrl.TryAdd(p.SourceUrl.Trim(), p);
        }

        var existingCandidates = await repository.GetProductCandidatesAsync(includeArchived: false, ct);
        var candidatesByKey = new Dictionary<string, ProductCandidate>(StringComparer.OrdinalIgnoreCase);
        var candidatesByUrl = new Dictionary<string, ProductCandidate>(StringComparer.OrdinalIgnoreCase);
        foreach (var c in existingCandidates)
        {
            if (c.CandidateStatus is CandidateStatus.Rejected or CandidateStatus.Archived)
                continue;
            candidatesByKey.TryAdd(c.CanonicalProductKey, c);
            candidatesByUrl.TryAdd(c.OriginalUrl.Trim(), c);
        }

        var seenBatchKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var seenBatchUrls = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        var previewRows = new List<DiscoveryPreviewRow>(parsed.Rows.Count);
        for (int i = 0; i < parsed.Rows.Count; i++)
        {
            ct.ThrowIfCancellationRequested();
            var row = parsed.Rows[i];
            if (!row.IsValid || string.IsNullOrWhiteSpace(row.CanonicalProductKey) || string.IsNullOrWhiteSpace(row.OriginalUrl))
            {
                previewRows.Add(new DiscoveryPreviewRow(row, false, false, false, null, null, null, CandidateStatus.Rejected));
                continue;
            }

            var key = row.CanonicalProductKey;
            var url = row.OriginalUrl.Trim();

            var dupInBatch = !seenBatchKeys.Add(key) | !seenBatchUrls.Add(url);

            productsByKey.TryGetValue(key, out var matchedProd);
            matchedProd ??= productsByUrl.GetValueOrDefault(url);

            candidatesByKey.TryGetValue(key, out var matchedCand);
            matchedCand ??= candidatesByUrl.GetValueOrDefault(url);

            var dupInCatalog = matchedProd != null;
            var dupInCandidates = matchedCand != null;

            var projectedStatus = dupInCatalog || dupInCandidates || dupInBatch
                ? CandidateStatus.Duplicate
                : string.IsNullOrWhiteSpace(row.ProductTitle)
                    ? CandidateStatus.NeedsMetadata
                    : CandidateStatus.ReadyForReview;

            previewRows.Add(new DiscoveryPreviewRow(
                Row: row,
                IsDuplicateInBatch: dupInBatch,
                IsDuplicateInCatalog: dupInCatalog,
                IsDuplicateInCandidates: dupInCandidates,
                MatchedProductId: matchedProd?.Id,
                MatchedProductTitle: matchedProd?.Title ?? matchedProd?.ProductKey,
                MatchedCandidateId: matchedCand?.Id,
                ProjectedStatus: projectedStatus));
        }

        return new DiscoveryPreviewResult(
            parsed.ProviderId,
            parsed.ProviderDisplayName,
            parsed.SourceKind,
            parsed.SourceReference,
            previewRows,
            parsed.Errors);
    }

    public async Task<CandidateImportCommitResult> CommitPreviewAsync(
        DiscoveryPreviewResult preview,
        bool saveDuplicatesForAudit = true,
        CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        var now = clock.GetUtcNow();
        var batchId = Guid.NewGuid().ToString("N");
        var toPersist = new List<ProductCandidate>();
        int savedDupes = 0;
        int skipped = 0;

        foreach (var item in preview.Rows)
        {
            ct.ThrowIfCancellationRequested();
            if (!item.Row.IsValid || item.IsDuplicateInBatch)
            {
                skipped++;
                continue;
            }

            if (item.IsDuplicate && !saveDuplicatesForAudit)
            {
                skipped++;
                continue;
            }

            var warnings = new List<string>(item.Row.Warnings);
            if (item.IsDuplicateInCatalog)
                warnings.Add($"Trùng với sản phẩm đã có trong kho D03: '{item.MatchedProductTitle ?? item.MatchedProductId}'. Không tự động ghi đè.");
            else if (item.IsDuplicateInCandidates)
                warnings.Add("Trùng với ứng viên đang có trong Product Hunter.");

            if (item.IsDuplicate) savedDupes++;

            toPersist.Add(new ProductCandidate(
                Id: Guid.NewGuid().ToString("N"),
                BatchId: batchId,
                Marketplace: item.Row.Marketplace!,
                OriginalUrl: item.Row.OriginalUrl!,
                CanonicalProductKey: item.Row.CanonicalProductKey!,
                ProductTitle: item.Row.ProductTitle,
                Description: item.Row.Description,
                Category: item.Row.Category,
                CurrentPriceVnd: item.Row.CurrentPriceVnd,
                OriginalPriceVnd: item.Row.OriginalPriceVnd,
                ShopName: item.Row.ShopName,
                Specifications: item.Row.Specifications,
                ImageReference: item.Row.ImageReference,
                AffiliateUrl: item.Row.AffiliateUrl,
                CommissionRate: item.Row.CommissionRate,
                EstimatedCommissionVnd: item.Row.EstimatedCommissionVnd,
                SourceProvider: item.Row.SourceName ?? preview.ProviderId,
                SourceReference: item.Row.SourceReference ?? preview.SourceReference,
                MetadataVerificationStatus: item.Row.VerifiedAtUtc.HasValue ? MetadataStatus.ManualVerified : MetadataStatus.Unverified,
                DiscoveredAtUtc: now,
                LastVerifiedAtUtc: item.Row.VerifiedAtUtc,
                CandidateStatus: item.ProjectedStatus,
                DuplicateProductId: item.MatchedProductId,
                DuplicateCandidateId: item.MatchedCandidateId,
                ImportedProductId: null,
                ValidationWarnings: warnings,
                CreatedUtc: now,
                UpdatedUtc: now));
        }

        var batch = new DiscoveryBatch(
            Id: batchId,
            ProviderId: preview.ProviderId,
            SourceKind: preview.SourceKind,
            SourceReference: preview.SourceReference,
            TotalRows: preview.TotalRows,
            ValidRows: preview.ValidUniqueRows,
            DuplicateRows: preview.DuplicateRows,
            InvalidRows: preview.InvalidRows,
            CreatedUtc: now);

        await repository.InsertDiscoveryBatchAndCandidatesAsync(batch, toPersist, ct);
        await LogAsync(
            "DISCOVERY_BATCH_IMPORTED",
            $"Đã nhập lô khám phá ({preview.ProviderId}): {toPersist.Count} ứng viên lưu ({preview.ValidUniqueRows} mới, {savedDupes} trùng, {preview.InvalidRows} lỗi).",
            ct);

        CandidatesChanged?.Invoke(this, EventArgs.Empty);
        return new CandidateImportCommitResult(batch, toPersist.Count, savedDupes, skipped);
    }

    public async Task<ProductCandidate> UpdateCandidateAsync(CandidateEditRequest request, CancellationToken ct = default)
    {
        var existing = await repository.GetProductCandidateByIdAsync(request.CandidateId, ct)
            ?? throw new InvalidOperationException("Không tìm thấy ứng viên sản phẩm.");

        if (request.CurrentPriceVnd < 0)
            throw new InvalidDataException("Giá hiện tại không được âm.");
        if (request.OriginalPriceVnd < 0)
            throw new InvalidDataException("Giá gốc không được âm.");
        if (request.CommissionRate is < 0 or > 100)
            throw new InvalidDataException("Tỷ lệ hoa hồng phải từ 0 đến 100%.");
        if (request.EstimatedCommissionVnd < 0)
            throw new InvalidDataException("Hoa hồng ước tính không được âm.");

        string? cleanImage = null;
        if (!string.IsNullOrWhiteSpace(request.ImageReference))
        {
            var trimmedImg = request.ImageReference.Trim();
            DomainValidation.ValidateHttpsUri(trimmedImg);
            cleanImage = trimmedImg;
        }

        string? cleanAffUrl = null;
        if (!string.IsNullOrWhiteSpace(request.AffiliateUrl))
            cleanAffUrl = DomainValidation.ValidateConvertedAffiliateUrl(request.AffiliateUrl, existing.OriginalUrl);

        var cleanTitle = string.IsNullOrWhiteSpace(request.ProductTitle) ? null : request.ProductTitle.Trim();
        var warnings = new List<string>();
        if (string.IsNullOrWhiteSpace(cleanTitle))
            warnings.Add("Thiếu tiêu đề sản phẩm; cần bổ sung trước khi đưa vào kho D03.");
        if (!string.IsNullOrWhiteSpace(cleanAffUrl))
            warnings.Add("Liên kết Affiliate giữ trạng thái MANUAL ONLY / QUẢNG BÁ CÔNG KHAI: BLOCKED cho tới khi xác nhận.");

        // Re-check duplicate against current D03 catalog
        var dupProduct = await repository.GetProductByKeyAsync(existing.CanonicalProductKey, ct)
            ?? await repository.GetProductBySourceUrlAsync(existing.OriginalUrl, ct);
        if (dupProduct != null && dupProduct.Id != existing.ImportedProductId)
            warnings.Add($"Trùng với sản phẩm đã có trong kho D03: '{dupProduct.Title ?? dupProduct.ProductKey}'.");

        var nextStatus = existing.CandidateStatus == CandidateStatus.Imported
            ? CandidateStatus.Imported
            : dupProduct != null
                ? CandidateStatus.Duplicate
                : string.IsNullOrWhiteSpace(cleanTitle)
                    ? CandidateStatus.NeedsMetadata
                    : CandidateStatus.ReadyForReview;

        var now = clock.GetUtcNow();
        var updated = existing with
        {
            ProductTitle = cleanTitle,
            Description = CleanOptional(request.Description),
            Category = CleanOptional(request.Category),
            CurrentPriceVnd = request.CurrentPriceVnd,
            OriginalPriceVnd = request.OriginalPriceVnd,
            ShopName = CleanOptional(request.ShopName),
            Specifications = CleanOptional(request.Specifications),
            ImageReference = cleanImage,
            AffiliateUrl = cleanAffUrl,
            CommissionRate = request.CommissionRate,
            EstimatedCommissionVnd = request.EstimatedCommissionVnd,
            MetadataVerificationStatus = request.MarkVerified ? MetadataStatus.ManualVerified : existing.MetadataVerificationStatus,
            LastVerifiedAtUtc = request.MarkVerified ? now : existing.LastVerifiedAtUtc,
            DuplicateProductId = dupProduct?.Id,
            CandidateStatus = nextStatus,
            ValidationWarnings = warnings,
            UpdatedUtc = now
        };

        await repository.UpsertProductCandidateAsync(updated, ct);
        await LogAsync("CANDIDATE_UPDATED", $"Đã cập nhật metadata ứng viên {updated.CanonicalProductKey} ({updated.CandidateStatus}).", ct);
        CandidatesChanged?.Invoke(this, EventArgs.Empty);
        return updated;
    }

    public async Task<BulkPromotionResult> PromoteCandidatesToCatalogAsync(
        IReadOnlyList<string> candidateIds,
        CancellationToken ct = default)
    {
        if (candidateIds.Count == 0)
            return new BulkPromotionResult(0, 0, 0, [], ["Chưa chọn ứng viên nào để đưa vào kho D03."]);

        var existingProducts = await repository.GetProductsAsync(includeArchived: true, ct);
        var existingKeys = new HashSet<string>(existingProducts.Select(p => p.ProductKey), StringComparer.OrdinalIgnoreCase);
        var existingUrls = new HashSet<string>(existingProducts.Select(p => p.SourceUrl.Trim()), StringComparer.OrdinalIgnoreCase);

        var now = clock.GetUtcNow();
        var entries = new List<CandidatePromotionEntry>();
        var skippedReasons = new List<string>();
        int affCount = 0;

        foreach (var id in candidateIds.Distinct(StringComparer.Ordinal))
        {
            ct.ThrowIfCancellationRequested();
            var c = await repository.GetProductCandidateByIdAsync(id, ct);
            if (c == null)
            {
                skippedReasons.Add($"Không tìm thấy ứng viên {id}.");
                continue;
            }
            if (c.CandidateStatus == CandidateStatus.Imported || c.ImportedProductId != null)
            {
                skippedReasons.Add($"'{c.ProductTitle ?? c.CanonicalProductKey}': đã được đưa vào kho D03 trước đó.");
                continue;
            }
            if (c.CandidateStatus is CandidateStatus.Rejected or CandidateStatus.Archived)
            {
                skippedReasons.Add($"'{c.ProductTitle ?? c.CanonicalProductKey}': đang ở trạng thái {c.CandidateStatus}.");
                continue;
            }
            if (string.IsNullOrWhiteSpace(c.ProductTitle))
            {
                skippedReasons.Add($"'{c.CanonicalProductKey}': thiếu tiêu đề sản phẩm (cần bổ sung metadata trước khi đưa vào D03).");
                continue;
            }
            if (existingKeys.Contains(c.CanonicalProductKey) || existingUrls.Contains(c.OriginalUrl.Trim()))
            {
                skippedReasons.Add($"'{c.ProductTitle}': trùng sản phẩm đã tồn tại trong kho D03 (không tự ghi đè).");
                continue;
            }

            existingKeys.Add(c.CanonicalProductKey);
            existingUrls.Add(c.OriginalUrl.Trim());

            var newProductId = Guid.NewGuid().ToString("N");
            var newProduct = new Product(
                Id: newProductId,
                ProductKey: c.CanonicalProductKey,
                Marketplace: c.Marketplace,
                SourceUrl: c.OriginalUrl.Trim(),
                Title: c.ProductTitle.Trim(),
                Category: c.Category,
                ImageUrl: c.ImageReference,
                MetadataStatus: c.MetadataVerificationStatus,
                Notes: string.IsNullOrWhiteSpace(c.SourceReference)
                    ? $"Nhập từ Product Hunter ({c.SourceProvider})"
                    : $"Nhập từ Product Hunter ({c.SourceProvider} · {c.SourceReference})",
                CreatedUtc: now,
                UpdatedUtc: now,
                Description: c.Description,
                CurrentPriceVnd: c.CurrentPriceVnd,
                OriginalPriceVnd: c.OriginalPriceVnd,
                ShopName: c.ShopName,
                Specifications: c.Specifications,
                LocalImagePaths: null,
                MetadataSource: $"ProductHunter:{c.SourceProvider}",
                LastVerifiedUtc: c.LastVerifiedAtUtc,
                IsArchived: false);

            AffiliateLink? newLink = null;
            if (!string.IsNullOrWhiteSpace(c.AffiliateUrl))
            {
                var exactAff = DomainValidation.ValidateConvertedAffiliateUrl(c.AffiliateUrl, c.OriginalUrl);
                var eligibility = affiliateProvider.Capabilities.PublicPromotionEligibility
                    ? EligibilityStatus.Confirmed
                    : EligibilityStatus.Blocked;

                newLink = new AffiliateLink(
                    Id: Guid.NewGuid().ToString("N"),
                    ProductId: newProductId,
                    ProviderName: AffiliateLinkService.DefaultProviderName,
                    OriginalUrl: c.OriginalUrl.Trim(),
                    ConvertedUrl: exactAff,
                    CommissionPercent: c.CommissionRate,
                    EstimatedCommissionVnd: c.EstimatedCommissionVnd,
                    AttributionStatus: AttributionStatus.ManualOnly,
                    EligibilityStatus: eligibility,
                    CreatedUtc: now,
                    UpdatedUtc: now,
                    ConversionMethod: ConversionMethod.ManualImport,
                    VerificationStatus: AffiliateVerificationStatus.OperatorEntered,
                    LastVerifiedUtc: c.LastVerifiedAtUtc,
                    Notes: $"Nhập kèm từ Product Hunter ({c.SourceProvider})",
                    IsArchived: false);
                affCount++;
            }

            var updatedCandidate = c with
            {
                CandidateStatus = CandidateStatus.Imported,
                ImportedProductId = newProductId,
                UpdatedUtc = now
            };

            entries.Add(new CandidatePromotionEntry(updatedCandidate, newProduct, newLink));
        }

        if (entries.Count > 0)
        {
            // Single atomic SQLite transaction for all promoted products + affiliate links + candidate states
            await repository.PromoteCandidatesTransactionAsync(entries, ct);
            await LogAsync(
                "CANDIDATES_PROMOTED_TO_D03",
                $"Đã đưa {entries.Count} ứng viên vào kho sản phẩm D03 ({affCount} liên kết affiliate kèm theo, bỏ qua {skippedReasons.Count}).",
                ct);

            // Notify D03 Catalog, D04 Affiliate Links, D06 AI Content Studio & D01 Dashboard immediately (no restart!)
            CandidatesChanged?.Invoke(this, EventArgs.Empty);
            productService.NotifyCatalogChanged();
            if (affCount > 0)
                affiliateLinkService.NotifyLinksChanged();
        }

        return new BulkPromotionResult(
            PromotedCount: entries.Count,
            AffiliateLinksCreatedCount: affCount,
            SkippedCount: skippedReasons.Count,
            PromotedProductIds: entries.Select(e => e.NewProduct.Id).ToArray(),
            SkippedReasons: skippedReasons);
    }

    public async Task<int> RejectCandidatesAsync(IReadOnlyList<string> candidateIds, CancellationToken ct = default)
    {
        var now = clock.GetUtcNow();
        int count = 0;
        foreach (var id in candidateIds.Distinct(StringComparer.Ordinal))
        {
            var c = await repository.GetProductCandidateByIdAsync(id, ct);
            if (c == null || c.CandidateStatus == CandidateStatus.Imported) continue;
            await repository.UpsertProductCandidateAsync(c with { CandidateStatus = CandidateStatus.Rejected, UpdatedUtc = now }, ct);
            count++;
        }
        if (count > 0)
        {
            await LogAsync("CANDIDATES_REJECTED", $"Đã từ chối {count} ứng viên trong Product Hunter.", ct);
            CandidatesChanged?.Invoke(this, EventArgs.Empty);
        }
        return count;
    }

    public async Task<int> SetArchivedAsync(IReadOnlyList<string> candidateIds, bool archived, CancellationToken ct = default)
    {
        var now = clock.GetUtcNow();
        int count = 0;
        foreach (var id in candidateIds.Distinct(StringComparer.Ordinal))
        {
            var c = await repository.GetProductCandidateByIdAsync(id, ct);
            if (c == null) continue;
            var nextStatus = archived
                ? CandidateStatus.Archived
                : c.ImportedProductId != null
                    ? CandidateStatus.Imported
                    : c.DuplicateProductId != null
                        ? CandidateStatus.Duplicate
                        : string.IsNullOrWhiteSpace(c.ProductTitle)
                            ? CandidateStatus.NeedsMetadata
                            : CandidateStatus.ReadyForReview;
            await repository.UpsertProductCandidateAsync(c with { CandidateStatus = nextStatus, UpdatedUtc = now }, ct);
            count++;
        }
        if (count > 0)
        {
            await LogAsync(archived ? "CANDIDATES_ARCHIVED" : "CANDIDATES_RESTORED",
                archived ? $"Đã lưu trữ {count} ứng viên." : $"Đã khôi phục {count} ứng viên.", ct);
            CandidatesChanged?.Invoke(this, EventArgs.Empty);
        }
        return count;
    }

    public async Task<IReadOnlyList<CandidateViewItem>> QueryCandidatesAsync(
        string? search = null,
        string? marketplace = null,
        CandidateStatus? status = null,
        string? sourceProvider = null,
        bool? onlyDuplicates = null,
        bool includeArchived = false,
        CancellationToken ct = default)
    {
        var candidates = await repository.GetProductCandidatesAsync(includeArchived, ct);
        var products = (await repository.GetProductsAsync(includeArchived: true, ct)).ToDictionary(p => p.Id);

        IEnumerable<CandidateViewItem> items = candidates.Select(c => new CandidateViewItem(
            c,
            c.DuplicateProductId != null ? products.GetValueOrDefault(c.DuplicateProductId) : null,
            c.ImportedProductId != null ? products.GetValueOrDefault(c.ImportedProductId) : null));

        if (!string.IsNullOrWhiteSpace(marketplace) && marketplace != "Tất cả sàn")
            items = items.Where(x => string.Equals(x.Candidate.Marketplace, marketplace, StringComparison.OrdinalIgnoreCase));

        if (status.HasValue)
            items = items.Where(x => x.Candidate.CandidateStatus == status.Value);

        if (!string.IsNullOrWhiteSpace(sourceProvider) && sourceProvider != "Tất cả nguồn")
            items = items.Where(x => string.Equals(x.Candidate.SourceProvider, sourceProvider, StringComparison.OrdinalIgnoreCase));

        if (onlyDuplicates.HasValue)
            items = items.Where(x => x.IsDuplicate == onlyDuplicates.Value);

        if (!string.IsNullOrWhiteSpace(search))
        {
            var q = search.Trim();
            items = items.Where(x =>
                (x.Candidate.ProductTitle?.Contains(q, StringComparison.OrdinalIgnoreCase) ?? false) ||
                x.Candidate.OriginalUrl.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                x.Candidate.CanonicalProductKey.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                (x.Candidate.Category?.Contains(q, StringComparison.OrdinalIgnoreCase) ?? false) ||
                (x.Candidate.ShopName?.Contains(q, StringComparison.OrdinalIgnoreCase) ?? false) ||
                x.Candidate.SourceProvider.Contains(q, StringComparison.OrdinalIgnoreCase));
        }

        return items.ToArray();
    }

    public async Task<DiscoverySummaryMetrics> GetSummaryMetricsAsync(CancellationToken ct = default)
    {
        var all = await repository.GetProductCandidatesAsync(includeArchived: true, ct);
        var active = all.Where(c => c.CandidateStatus != CandidateStatus.Archived).ToArray();
        return new DiscoverySummaryMetrics(
            TotalActiveCandidates: active.Length,
            AwaitingReviewCount: active.Count(c => c.CandidateStatus is CandidateStatus.New or CandidateStatus.ReadyForReview or CandidateStatus.NeedsMetadata),
            NeedsMetadataCount: active.Count(c => c.CandidateStatus == CandidateStatus.NeedsMetadata),
            DuplicateCount: active.Count(c => c.CandidateStatus == CandidateStatus.Duplicate),
            ImportedCount: active.Count(c => c.CandidateStatus == CandidateStatus.Imported),
            RejectedCount: active.Count(c => c.CandidateStatus == CandidateStatus.Rejected),
            ArchivedCount: all.Count(c => c.CandidateStatus == CandidateStatus.Archived));
    }

    private static string? CleanOptional(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private Task LogAsync(string eventId, string message, CancellationToken ct) =>
        repository.InsertActivityLogAsync(new ActivityLogEntry(
            Guid.NewGuid().ToString("N"),
            eventId,
            null,
            "Information",
            "ProductHunter",
            redactor.Redact(message),
            "OK",
            clock.GetUtcNow()), ct);
}
