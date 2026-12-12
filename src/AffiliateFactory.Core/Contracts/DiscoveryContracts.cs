using AffiliateFactory.Core.Enums;

namespace AffiliateFactory.Core.Contracts;

public sealed record DiscoveryProviderCapabilities(
    bool IsAvailable,
    bool SupportsSingleUrl,
    bool SupportsBulkUrls,
    bool SupportsCsvImport,
    bool SupportsClipboard,
    bool SupportsLiveMarketplaceApi,
    string AvailabilityStatus,
    string StatusReason);

public sealed record DiscoveryRequest(
    string? RawText = null,
    string? FilePath = null,
    string? ExplicitMarketplace = null,
    string? SourceReference = null);

public sealed record DiscoveryProgress(
    int ProcessedRows,
    int TotalRows,
    string StageMessage);

public sealed record DiscoveryRowResult(
    int RowNumber,
    bool IsValid,
    string RawInput,
    string? Marketplace,
    string? OriginalUrl,
    string? CanonicalProductKey,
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
    string? SourceName,
    string? SourceReference,
    DateTimeOffset? VerifiedAtUtc,
    string? ErrorMessage,
    IReadOnlyList<string> Warnings);

public sealed record DiscoveryParseResult(
    string ProviderId,
    string ProviderDisplayName,
    DiscoverySourceKind SourceKind,
    string? SourceReference,
    IReadOnlyList<DiscoveryRowResult> Rows,
    IReadOnlyList<string> Errors);

public interface IProductDiscoveryProvider
{
    string ProviderId { get; }
    string DisplayName { get; }
    DiscoverySourceKind SourceKind { get; }
    DiscoveryProviderCapabilities Capabilities { get; }
    Task<DiscoveryParseResult> DiscoverAsync(
        DiscoveryRequest request,
        IProgress<DiscoveryProgress>? progress = null,
        CancellationToken ct = default);
}
