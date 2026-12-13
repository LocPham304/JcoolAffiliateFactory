namespace AffiliateFactory.Core.Enums;

public enum PlatformType
{
    Gemini,
    Threads,
    Facebook,
    MuasamPro
}

public enum ConnectionStatus
{
    NotConfigured,
    Configured,
    Connecting,
    Connected,
    Expired,
    PermissionRequired,
    ManualOnly,
    Blocked,
    Error
}

public enum IntegrationCapabilityStatus
{
    Verified,
    SupportedButNotTested,
    RequiresPermission,
    ManualOnly,
    Unsupported,
    Blocked
}

public enum MetadataStatus
{
    Unverified,
    ManualVerified
}

public enum AttributionStatus
{
    Unverified,
    ManualOnly,
    Blocked
}

public enum EligibilityStatus
{
    Blocked,
    Unverified,
    Confirmed
}

public enum ConversionMethod
{
    ManualImport,
    OfficialApi,
    ApprovedAutomation
}

public enum AffiliateVerificationStatus
{
    OperatorEntered,
    ProviderVerified,
    Unverified
}

public enum ProductSortBy
{
    CreatedDesc,
    PriceAsc,
    PriceDesc,
    EstimatedCommissionDesc
}

public enum SocialChannel
{
    Threads,
    Facebook
}

public enum ReviewStatus
{
    Draft,
    Generated,
    NeedsReview,
    Pending,
    ApprovedDryOnly,
    ApprovedLive,
    Rejected,
    Archived
}

public enum ContentType
{
    ThreadsPost,
    FacebookPagePost,
    ShortIntroduction,
    DealAnnouncement,
    FeatureSummary,
    ProductComparison,
    ManualReplyDraft
}

public enum ContentStyle
{
    GenZNatural,
    FriendlyConversational,
    Informative,
    Minimal,
    Professional,
    DealFocused
}

public enum ContentLength
{
    Short,
    Medium,
    Long
}

public enum OpportunitySourceType
{
    ManualPrompt,
    ThreadsKeyword,
    FacebookPageComment
}

public enum OpportunityIntent
{
    Unknown,
    Shopping,
    Other
}

public enum OpportunityStatus
{
    New,
    Classified,
    Drafted,
    Ignored,
    RequiresPermission
}

public enum PublishingStatus
{
    Pending,
    Published,
    NeedsReconciliation,
    DryRunLogged,
    Publishing,
    Failed,
    OutcomeUnknown,
    PermissionRequired,
    Blocked
}

public enum WorkerJobState
{
    Idle,
    Running,
    Stopping,
    Stopped,
    Faulted
}

public enum CandidateStatus
{
    New,
    NeedsMetadata,
    ReadyForReview,
    Duplicate,
    Imported,
    Rejected,
    Archived
}

public enum DiscoverySourceKind
{
    ManualUrl,
    Clipboard,
    CsvFile,
    AuthorizedFeed,
    MarketplaceApi
}
