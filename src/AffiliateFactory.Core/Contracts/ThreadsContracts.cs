using AffiliateFactory.Core.Enums;

namespace AffiliateFactory.Core.Contracts;

public sealed record ThreadsQuota(int Used, int Total)
{
    public string Label => $"threads_content_publish · đã kiểm tra · {Used}/{Total} bài trong 24 giờ";
}

public sealed record ThreadsPostResult(string Id, string? Permalink, DateTimeOffset? PublishedUtc);

// One immutable identity and credential per operation. No access token is exposed to the UI.
public interface IThreadsSession
{
    string AccountId { get; }
    Task<ThreadsQuota> CheckQuotaAsync(CancellationToken ct);
    Task<string> CreateTextAsync(string text, bool aiGenerated, CancellationToken ct);
    Task<string> StatusAsync(string container, CancellationToken ct);
    Task<string> PublishContainerAsync(string container, CancellationToken ct);
    Task<ThreadsPostResult> VerifyPostAsync(string postId, CancellationToken ct);
    Task<ThreadsPostResult?> FindPublishedAsync(string container, string digest, DateTimeOffset since, CancellationToken ct);
}

public interface IThreadsGateway
{
    Task<IThreadsSession> OpenAsync(string expectedId, CancellationToken ct);
    Task RefreshAsync(string expectedId, string? serverToken, CancellationToken ct);
}

public sealed record ThreadsOperation(string Id, string AccountId, string? DraftId, string Digest,
    PublishingStatus Status, DateTimeOffset CreatedUtc, DateTimeOffset LastAttemptUtc,
    string? ContainerId = null, string? PostId = null, string? Permalink = null,
    DateTimeOffset? PublishedUtc = null, string? Error = null)
{
    public string StatusLabel => Status switch
    {
        PublishingStatus.Published => "Đã xác minh",
        PublishingStatus.Publishing => "Đang xử lý",
        PublishingStatus.OutcomeUnknown => "Chờ đối soát",
        PublishingStatus.PermissionRequired => "Cần cấp quyền",
        PublishingStatus.Blocked => "Bị chặn",
        _ => "Thất bại"
    };
}

public interface IThreadsJournal
{
    Task ReserveAsync(ThreadsOperation item, string key, CancellationToken ct);
    Task SaveAsync(ThreadsOperation item);
    Task<IReadOnlyList<ThreadsOperation>> ReadAsync(CancellationToken ct);
}
