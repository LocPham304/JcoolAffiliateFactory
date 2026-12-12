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
    NotConnected,
    Connected,
    Expired,
    RequiresPermission,
    Blocked,
    ManualOnly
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

public enum SocialChannel
{
    Threads,
    Facebook
}

public enum ReviewStatus
{
    Pending,
    ApprovedDryOnly,
    ApprovedLive,
    Rejected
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
    DryRunLogged
}

public enum WorkerJobState
{
    Idle,
    Running,
    Stopping,
    Stopped,
    Faulted
}
