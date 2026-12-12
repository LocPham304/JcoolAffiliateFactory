using AffiliateFactory.Core.Entities;
using AffiliateFactory.Core.Enums;

namespace AffiliateFactory.Core.Contracts;

public interface IDatabaseInitializer
{
    string DatabasePath { get; }
    Task InitializeAsync(CancellationToken ct = default);
    Task<IReadOnlyList<string>> GetAppliedMigrationsAsync(CancellationToken ct = default);
}

public sealed record CandidatePromotionEntry(
    ProductCandidate UpdatedCandidate,
    Product NewProduct,
    AffiliateLink? OptionalAffiliateLink);

public interface IAppRepository
{
    Task UpsertAccountAsync(Account account, CancellationToken ct = default);
    Task<IReadOnlyList<Account>> GetAccountsAsync(CancellationToken ct = default);

    Task UpsertProductAsync(Product product, CancellationToken ct = default);
    Task<Product?> GetProductByIdAsync(string id, CancellationToken ct = default);
    Task<Product?> GetProductByKeyAsync(string productKey, CancellationToken ct = default);
    Task<Product?> GetProductBySourceUrlAsync(string sourceUrl, CancellationToken ct = default);
    Task<IReadOnlyList<Product>> GetProductsAsync(bool includeArchived = false, CancellationToken ct = default);
    Task DeleteProductAsync(string id, CancellationToken ct = default);

    Task UpsertAffiliateLinkAsync(AffiliateLink link, CancellationToken ct = default);
    Task<AffiliateLink?> GetAffiliateLinkByIdAsync(string id, CancellationToken ct = default);
    Task<IReadOnlyList<AffiliateLink>> GetAffiliateLinksByProductAsync(string productId, bool includeArchived = false, CancellationToken ct = default);
    Task<IReadOnlyList<AffiliateLink>> GetAllAffiliateLinksAsync(bool includeArchived = false, CancellationToken ct = default);

    Task UpsertContentDraftAsync(ContentDraft draft, CancellationToken ct = default);
    Task<ContentDraft?> GetContentDraftByIdAsync(string id, CancellationToken ct = default);
    Task<IReadOnlyList<ContentDraft>> GetContentDraftsAsync(bool includeArchived = false, CancellationToken ct = default);
    Task DeleteContentDraftAsync(string id, CancellationToken ct = default);

    Task InsertDiscoveryBatchAndCandidatesAsync(DiscoveryBatch batch, IReadOnlyList<ProductCandidate> candidates, CancellationToken ct = default);
    Task UpsertProductCandidateAsync(ProductCandidate candidate, CancellationToken ct = default);
    Task<ProductCandidate?> GetProductCandidateByIdAsync(string id, CancellationToken ct = default);
    Task<IReadOnlyList<ProductCandidate>> GetProductCandidatesAsync(bool includeArchived = false, CancellationToken ct = default);
    Task<IReadOnlyList<DiscoveryBatch>> GetRecentDiscoveryBatchesAsync(int limit = 20, CancellationToken ct = default);
    Task PromoteCandidatesTransactionAsync(IReadOnlyList<CandidatePromotionEntry> entries, CancellationToken ct = default);

    Task UpsertOpportunityAsync(Opportunity opportunity, CancellationToken ct = default);
    Task<IReadOnlyList<Opportunity>> GetOpportunitiesAsync(CancellationToken ct = default);

    Task UpsertReplyDraftAsync(ReplyDraft replyDraft, CancellationToken ct = default);
    Task<IReadOnlyList<ReplyDraft>> GetReplyDraftsByOpportunityAsync(string opportunityId, CancellationToken ct = default);

    Task<PublishingReceipt?> GetPublishingReceiptByKeyAsync(string deduplicationKey, CancellationToken ct = default);
    Task UpsertPublishingReceiptAsync(PublishingReceipt receipt, CancellationToken ct = default);
    Task<IReadOnlyList<PublishingReceipt>> GetPublishingReceiptsAsync(CancellationToken ct = default);

    Task UpsertAiUsageAsync(AiUsageRecord usage, CancellationToken ct = default);
    Task<AiUsageRecord?> GetAiUsageAsync(string providerName, string pacificDate, CancellationToken ct = default);

    Task InsertActivityLogAsync(ActivityLogEntry entry, CancellationToken ct = default);
    Task<IReadOnlyList<ActivityLogEntry>> GetRecentActivityLogsAsync(int limit = 25, CancellationToken ct = default);

    Task SetSettingAsync(string key, string? value, DateTimeOffset updatedUtc, CancellationToken ct = default);
    Task<string?> GetSettingAsync(string key, CancellationToken ct = default);
    Task<IReadOnlyDictionary<string, string?>> GetAllSettingsAsync(CancellationToken ct = default);

    Task<DatabaseSummary> GetSummaryAsync(CancellationToken ct = default);
}

public interface ISensitiveDataRedactor
{
    string Redact(string? input);
}

public interface IProductImageStorage
{
    string ImagesRootDirectory { get; }
    Task<string> ImportLocalImageAsync(string productId, string sourceFilePath, CancellationToken ct = default);
    void DeleteImageFile(string storedFilePath);
}

public sealed record WorkerStatusSnapshot(
    WorkerJobState State,
    string? CurrentJobName,
    string? LastCorrelationId,
    string? LastErrorMessage,
    DateTimeOffset? LastCompletedUtc,
    int CompletedJobsCount);

public interface IWorkerCoordinator
{
    WorkerStatusSnapshot GetStatus();
    event EventHandler<WorkerStatusSnapshot>? StatusChanged;
    Task<string> RunJobAsync(string jobName, Func<CancellationToken, Task> work, CancellationToken ct = default);
    Task StopCurrentJobAsync();
}
