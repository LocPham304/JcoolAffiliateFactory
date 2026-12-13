using System.Globalization;
using AffiliateFactory.Core.Contracts;
using AffiliateFactory.Core.Enums;
using Dapper;

namespace AffiliateFactory.Infrastructure.Persistence;

public sealed class SqliteThreadsJournal(SqliteConnectionFactory factory) : IThreadsJournal
{
    public async Task ReserveAsync(ThreadsOperation item, string key, CancellationToken ct)
    {
        await using var db = factory.CreateConnection();
        // The existing unique index arbitrates concurrent reservations, including across processes.
        var rows = await db.ExecuteAsync(new CommandDefinition("""
            INSERT INTO PublishingReceipts
                (Id,DeduplicationKey,Channel,TargetId,ContentDraftId,Status,IsDryRun,AttemptedUtc,UpdatedUtc,FinalHash)
            VALUES (@Id,@key,'Threads',@AccountId,@DraftId,'Publishing',0,@now,@now,@Digest)
            ON CONFLICT(DeduplicationKey) DO NOTHING
            """, new { item.Id, key, item.AccountId, item.DraftId, now = item.CreatedUtc.ToString("O"), item.Digest },
            cancellationToken: ct));
        if (rows != 1) throw new InvalidDataException("Đã gửi hoặc đang chờ đối soát nội dung này. Xem lịch sử.");
    }

    public async Task SaveAsync(ThreadsOperation item)
    {
        await using var db = factory.CreateConnection();
        // Only an unequivocal rejection releases the hash for a new, separately approved attempt.
        var rows = await db.ExecuteAsync("""
            UPDATE PublishingReceipts SET Status=@status, ContainerId=@ContainerId, RemotePostId=@PostId,
                Permalink=@Permalink, PublishedUtc=@published, UpdatedUtc=@last, SafeError=@Error,
                DeduplicationKey=CASE WHEN @release THEN 'failed:' || Id ELSE DeduplicationKey END
            WHERE Id=@Id AND FinalHash=@Digest AND Status IN ('Publishing','OutcomeUnknown')
            """, new
        {
            item.Id, item.Digest, status = item.Status.ToString(), item.ContainerId, item.PostId,
            item.Permalink, published = item.PublishedUtc?.ToString("O"), last = item.LastAttemptUtc.ToString("O"),
            item.Error, release = item.Status is PublishingStatus.Failed or PublishingStatus.PermissionRequired or PublishingStatus.Blocked
        });
        if (rows != 1) throw new InvalidOperationException("Biên nhận đã thay đổi. Tải lại lịch sử.");
    }

    public async Task<IReadOnlyList<ThreadsOperation>> ReadAsync(CancellationToken ct)
    {
        await using var db = factory.CreateConnection();
        var rows = await db.QueryAsync<Row>(new CommandDefinition("""
            SELECT Id,TargetId,ContentDraftId,FinalHash,Status,AttemptedUtc,UpdatedUtc,ContainerId,RemotePostId,
                Permalink,PublishedUtc,SafeError FROM PublishingReceipts WHERE Channel='Threads' AND IsDryRun=0
                AND FinalHash IS NOT NULL ORDER BY AttemptedUtc DESC
            """, cancellationToken: ct));
        static DateTimeOffset Time(string value) => DateTimeOffset.Parse(value,CultureInfo.InvariantCulture);
        return rows.Select(r => new ThreadsOperation(r.Id,r.TargetId,r.ContentDraftId,r.FinalHash,
            Enum.Parse<PublishingStatus>(r.Status),Time(r.AttemptedUtc),Time(r.UpdatedUtc),r.ContainerId,
            r.RemotePostId,r.Permalink,r.PublishedUtc == null ? null : Time(r.PublishedUtc),r.SafeError)).ToArray();
    }

    private sealed record Row(string Id,string TargetId,string? ContentDraftId,string FinalHash,string Status,
        string AttemptedUtc,string UpdatedUtc,string? ContainerId,string? RemotePostId,string? Permalink,
        string? PublishedUtc,string? SafeError);
}
