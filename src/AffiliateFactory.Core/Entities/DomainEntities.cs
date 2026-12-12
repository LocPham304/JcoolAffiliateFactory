using AffiliateFactory.Core.Enums;

namespace AffiliateFactory.Core.Entities;

public sealed record Account(
    string Id,
    PlatformType Platform,
    string? ExternalAccountId,
    string? DisplayName,
    ConnectionStatus ConnectionStatus,
    string? CredentialKey,
    DateTimeOffset? TokenExpiresUtc,
    DateTimeOffset? LastVerifiedUtc,
    DateTimeOffset CreatedUtc,
    DateTimeOffset UpdatedUtc);

public sealed record Product(
    string Id,
    string ProductKey,
    string Marketplace,
    string SourceUrl,
    string? Title,
    string? Category,
    string? ImageUrl,
    MetadataStatus MetadataStatus,
    string? Notes,
    DateTimeOffset CreatedUtc,
    DateTimeOffset UpdatedUtc,
    string? Description = null,
    decimal? CurrentPriceVnd = null,
    decimal? OriginalPriceVnd = null,
    string? ShopName = null,
    string? Specifications = null,
    IReadOnlyList<string>? LocalImagePaths = null,
    string MetadataSource = "OperatorManual",
    DateTimeOffset? LastVerifiedUtc = null,
    bool IsArchived = false);

public sealed record AffiliateLink(
    string Id,
    string ProductId,
    string ProviderName,
    string OriginalUrl,
    string? ConvertedUrl,
    decimal? CommissionPercent,
    decimal? EstimatedCommissionVnd,
    AttributionStatus AttributionStatus,
    EligibilityStatus EligibilityStatus,
    DateTimeOffset CreatedUtc,
    DateTimeOffset UpdatedUtc,
    ConversionMethod ConversionMethod = ConversionMethod.ManualImport,
    AffiliateVerificationStatus VerificationStatus = AffiliateVerificationStatus.OperatorEntered,
    DateTimeOffset? LastVerifiedUtc = null,
    string? Notes = null,
    bool IsArchived = false);

public sealed record ContentDraft(
    string Id,
    string ProductId,
    SocialChannel Channel,
    string? TitleIntro,
    string BodyText,
    string DisclosureText,
    string? MediaKey,
    string ContentDigestSha256,
    ReviewStatus ReviewStatus,
    bool IsDryRun,
    DateTimeOffset? ReviewedUtc,
    DateTimeOffset CreatedUtc,
    DateTimeOffset UpdatedUtc,
    string? AffiliateLinkId = null,
    string? ProviderName = null,
    string? ModelId = null,
    string? PromptVersion = null,
    ContentType ContentType = ContentType.ThreadsPost,
    ContentStyle Style = ContentStyle.FriendlyConversational,
    ContentLength Length = ContentLength.Medium,
    string? CallToAction = null,
    IReadOnlyList<string>? Hashtags = null,
    IReadOnlyList<string>? ReferencedFacts = null,
    IReadOnlyList<string>? ValidationWarnings = null,
    string? AppendedAffiliateUrl = null,
    EligibilityStatus AffiliateEligibilityStatus = EligibilityStatus.Blocked,
    int VariantIndex = 1,
    bool IsArchived = false);

public sealed record Opportunity(
    string Id,
    OpportunitySourceType SourceType,
    string? SourceExternalId,
    string PromptSummary,
    OpportunityIntent Intent,
    string? MatchedProductId,
    OpportunityStatus Status,
    DateTimeOffset CreatedUtc,
    DateTimeOffset UpdatedUtc);

public sealed record ReplyDraft(
    string Id,
    string OpportunityId,
    string? ProductId,
    SocialChannel Channel,
    string ReplyText,
    string DisclosureText,
    string ContentDigestSha256,
    ReviewStatus ReviewStatus,
    DateTimeOffset? ReviewedUtc,
    DateTimeOffset CreatedUtc,
    DateTimeOffset UpdatedUtc);

public sealed record PublishingReceipt(
    string Id,
    string DeduplicationKey,
    SocialChannel Channel,
    string TargetId,
    string? ContentDraftId,
    string? ReplyDraftId,
    PublishingStatus Status,
    string? RemotePostId,
    bool IsDryRun,
    DateTimeOffset AttemptedUtc,
    DateTimeOffset UpdatedUtc);

public sealed record AiUsageRecord(
    string Id,
    string ProviderName,
    string ModelId,
    string PacificDate,
    int HttpRequests,
    int GenerationCalls,
    int CacheHits,
    long InputTokens,
    long OutputTokens,
    long ThoughtTokens,
    long TotalTokens,
    long ReservedTokens,
    bool IsExhausted,
    DateTimeOffset? RetryAfterUtc,
    DateTimeOffset UpdatedUtc);

public sealed record ActivityLogEntry(
    string Id,
    string EventId,
    string? CorrelationId,
    string Level,
    string Category,
    string Message,
    string? Status,
    DateTimeOffset CreatedUtc);

public sealed record AppSetting(
    string Key,
    string? Value,
    DateTimeOffset UpdatedUtc);

public sealed record ProductCandidate(
    string Id,
    string? BatchId,
    string Marketplace,
    string OriginalUrl,
    string CanonicalProductKey,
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
    string SourceProvider,
    string? SourceReference,
    MetadataStatus MetadataVerificationStatus,
    DateTimeOffset DiscoveredAtUtc,
    DateTimeOffset? LastVerifiedAtUtc,
    CandidateStatus CandidateStatus,
    string? DuplicateProductId,
    string? DuplicateCandidateId,
    string? ImportedProductId,
    IReadOnlyList<string>? ValidationWarnings,
    DateTimeOffset CreatedUtc,
    DateTimeOffset UpdatedUtc);

public sealed record DiscoveryBatch(
    string Id,
    string ProviderId,
    DiscoverySourceKind SourceKind,
    string? SourceReference,
    int TotalRows,
    int ValidRows,
    int DuplicateRows,
    int InvalidRows,
    DateTimeOffset CreatedUtc);

public sealed record DatabaseSummary(
    int Accounts,
    int Products,
    int AffiliateLinks,
    int ContentDrafts,
    int Opportunities,
    int ReplyDrafts,
    int PublishingReceipts,
    int AiUsageRecords,
    int ActivityLogs,
    int AppSettings,
    int AppliedMigrations,
    int ProductCandidates = 0);
