using AffiliateFactory.Core.Contracts;
using AffiliateFactory.Core.Entities;
using AffiliateFactory.Core.Enums;
using AffiliateFactory.Core.Validation;

namespace AffiliateFactory.Application.Services;

public sealed record AffiliateLinkUpsertRequest(
    string? Id,
    string ProductId,
    string ProviderName,
    string ConvertedUrl,
    decimal? CommissionPercent,
    decimal? ProviderReportedEstimatedVnd,
    string? Notes);

public sealed record AffiliateLinkViewItem(
    AffiliateLink Link,
    Product? Product,
    CommissionBreakdown Commission)
{
    public string ProductTitle => Product?.Title ?? Product?.ProductKey ?? Link.ProductId;
    public string Marketplace => Product?.Marketplace ?? "Không rõ";
    public decimal? ProductPriceVnd => Product?.CurrentPriceVnd;
    public decimal? DisplayEstimatedCommissionVnd =>
        Commission.ProviderReportedEstimatedVnd ?? Commission.EstimatedGrossCommissionVnd;
}

public sealed class AffiliateLinkService(
    IAppRepository repository,
    IAffiliateProvider affiliateProvider,
    ISensitiveDataRedactor redactor,
    TimeProvider clock)
{
    public const string DefaultProviderName = "Muasam.pro";

    public event EventHandler? LinksChanged;

    public void NotifyLinksChanged() => LinksChanged?.Invoke(this, EventArgs.Empty);

    public AffiliateProviderCapabilities ProviderCapabilities => affiliateProvider.Capabilities;

    public CommissionBreakdown PreviewCommission(decimal? productPriceVnd, decimal? commissionPercent, decimal? providerReportedVnd) =>
        DomainValidation.CalculateCommission(productPriceVnd, commissionPercent, providerReportedVnd);

    public async Task<AffiliateLink> SaveLinkAsync(AffiliateLinkUpsertRequest request, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(request.ProductId))
            throw new InvalidDataException("Vui lòng chọn sản phẩm liên kết.");

        var product = await repository.GetProductByIdAsync(request.ProductId, ct)
            ?? throw new InvalidOperationException("Không tìm thấy sản phẩm đã chọn trong kho.");

        // Validate converted URL safely without visiting it or stripping attribution parameters.
        var exactConvertedUrl = DomainValidation.ValidateConvertedAffiliateUrl(request.ConvertedUrl, product.SourceUrl);
        _ = DomainValidation.CalculateCommission(product.CurrentPriceVnd, request.CommissionPercent, request.ProviderReportedEstimatedVnd);

        var provider = string.IsNullOrWhiteSpace(request.ProviderName) ? DefaultProviderName : request.ProviderName.Trim();
        var existingLinks = await repository.GetAffiliateLinksByProductAsync(product.Id, includeArchived: true, ct);
        var isUpdate = !string.IsNullOrWhiteSpace(request.Id);
        var current = isUpdate ? existingLinks.FirstOrDefault(l => l.Id == request.Id) : null;
        if (isUpdate && current == null)
            throw new InvalidOperationException("Không tìm thấy liên kết affiliate cần cập nhật.");

        var duplicate = existingLinks.FirstOrDefault(l =>
            l.Id != current?.Id &&
            !l.IsArchived &&
            string.Equals(l.ProviderName, provider, StringComparison.OrdinalIgnoreCase) &&
            string.Equals(l.ConvertedUrl, exactConvertedUrl, StringComparison.Ordinal));
        if (duplicate != null)
            throw new InvalidOperationException("Liên kết affiliate này đã tồn tại cho sản phẩm và nhà cung cấp đã chọn.");

        var now = clock.GetUtcNow();
        // Public promotion eligibility MUST stay Blocked for Muasam.pro until provider confirms eligibility.
        var eligibility = affiliateProvider.Capabilities.PublicPromotionEligibility
            ? EligibilityStatus.Confirmed
            : EligibilityStatus.Blocked;

        var link = new AffiliateLink(
            Id: current?.Id ?? Guid.NewGuid().ToString("N"),
            ProductId: product.Id,
            ProviderName: provider,
            OriginalUrl: product.SourceUrl,
            ConvertedUrl: exactConvertedUrl,
            CommissionPercent: request.CommissionPercent,
            EstimatedCommissionVnd: request.ProviderReportedEstimatedVnd,
            AttributionStatus: AttributionStatus.ManualOnly,
            EligibilityStatus: eligibility,
            CreatedUtc: current?.CreatedUtc ?? now,
            UpdatedUtc: now,
            ConversionMethod: ConversionMethod.ManualImport,
            VerificationStatus: AffiliateVerificationStatus.OperatorEntered,
            LastVerifiedUtc: current?.LastVerifiedUtc,
            Notes: string.IsNullOrWhiteSpace(request.Notes) ? null : request.Notes.Trim(),
            IsArchived: current?.IsArchived ?? false);

        await repository.UpsertAffiliateLinkAsync(link, ct);
        await LogAsync(
            isUpdate ? "AFFILIATE_LINK_UPDATED" : "AFFILIATE_LINK_CREATED",
            $"{(isUpdate ? "Đã cập nhật" : "Đã lưu")} liên kết affiliate thủ công ({provider}, Eligibility={eligibility}) cho sản phẩm {product.ProductKey}.",
            ct);

        LinksChanged?.Invoke(this, EventArgs.Empty);
        return link;
    }

    public async Task<AffiliateLink> SetArchivedAsync(string linkId, bool archived, CancellationToken ct = default)
    {
        var existing = await repository.GetAffiliateLinkByIdAsync(linkId, ct)
            ?? throw new InvalidOperationException("Không tìm thấy liên kết affiliate.");
        var updated = existing with { IsArchived = archived, UpdatedUtc = clock.GetUtcNow() };
        await repository.UpsertAffiliateLinkAsync(updated, ct);
        await LogAsync(archived ? "AFFILIATE_LINK_ARCHIVED" : "AFFILIATE_LINK_RESTORED",
            archived ? $"Đã lưu trữ liên kết affiliate {updated.Id}." : $"Đã khôi phục liên kết affiliate {updated.Id}.", ct);
        LinksChanged?.Invoke(this, EventArgs.Empty);
        return updated;
    }

    public async Task<IReadOnlyList<AffiliateLinkViewItem>> QueryLinksAsync(
        string? search = null,
        string? productId = null,
        string? eligibilityFilter = null,
        bool includeArchived = false,
        CancellationToken ct = default)
    {
        var links = await repository.GetAllAffiliateLinksAsync(includeArchived, ct);
        var products = (await repository.GetProductsAsync(includeArchived: true, ct)).ToDictionary(p => p.Id);

        var items = links.Select(l =>
        {
            var prod = products.GetValueOrDefault(l.ProductId);
            var calc = DomainValidation.CalculateCommission(prod?.CurrentPriceVnd, l.CommissionPercent, l.EstimatedCommissionVnd);
            return new AffiliateLinkViewItem(l, prod, calc);
        });

        if (!string.IsNullOrWhiteSpace(productId))
            items = items.Where(x => x.Link.ProductId == productId);

        if (!string.IsNullOrWhiteSpace(eligibilityFilter) && eligibilityFilter != "Tất cả trạng thái")
            items = items.Where(x => string.Equals(x.Link.EligibilityStatus.ToString(), eligibilityFilter, StringComparison.OrdinalIgnoreCase));

        if (!string.IsNullOrWhiteSpace(search))
        {
            var q = search.Trim();
            items = items.Where(x =>
                x.ProductTitle.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                x.Link.ProviderName.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                (x.Link.ConvertedUrl?.Contains(q, StringComparison.OrdinalIgnoreCase) ?? false) ||
                x.Link.OriginalUrl.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                (x.Link.Notes?.Contains(q, StringComparison.OrdinalIgnoreCase) ?? false));
        }

        return items.ToArray();
    }

    private Task LogAsync(string eventId, string message, CancellationToken ct) =>
        repository.InsertActivityLogAsync(new ActivityLogEntry(
            Guid.NewGuid().ToString("N"),
            eventId,
            null,
            "Information",
            "AffiliateLinks",
            redactor.Redact(message),
            "OK",
            clock.GetUtcNow()), ct);
}
