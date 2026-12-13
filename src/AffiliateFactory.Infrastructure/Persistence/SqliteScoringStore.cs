using System.Text.Json;
using AffiliateFactory.Core.Contracts;
using AffiliateFactory.Core.Entities;
using Dapper;

namespace AffiliateFactory.Infrastructure.Persistence;

public sealed class SqliteScoringStore(SqliteConnectionFactory factory, TimeProvider clock) : IScoringStore
{
    private sealed record Entry(string? ProductId, string? CandidateId, string Kind, string Payload)
    {
        public ScoreTarget Target => new(ProductId ?? CandidateId!, CandidateId != null);
        public T Read<T>() => JsonSerializer.Deserialize<T>(Payload)!;
    }

    public async Task<ScoreState> ReadAsync(CancellationToken ct)
    {
        await using var db = factory.CreateConnection();
        using var results = await db.QueryMultipleAsync(new CommandDefinition("""
            SELECT Settings FROM ScoringProfiles ORDER BY Version DESC LIMIT 1;
            SELECT ProductId,CandidateId,Kind,Payload FROM ScoringHistory WHERE Id IN
                (SELECT MAX(Id) FROM ScoringHistory GROUP BY ProductId,CandidateId,Kind);
            SELECT count(*) AS Runs, coalesce(sum(CacheHit),0) AS Hits FROM ScoringHistory WHERE Kind='AI';
            """, cancellationToken: ct));
        var profile = JsonSerializer.Deserialize<ScoringProfile>(await results.ReadSingleAsync<string>())!;
        var rows = (await results.ReadAsync<Entry>()).ToLookup(r => r.Kind);
        var counts = await results.ReadSingleAsync<(int Runs,int Hits)>();
        return new(profile, rows["Demand"].ToDictionary(r => r.Target, r => r.Read<DemandEvidence>()),
            rows["Score"].ToDictionary(r => r.Target, r => r.Read<ProductScore>()),
            rows["AI"].ToDictionary(r => r.Target, r => r.Read<ProductEvaluation>()), counts.Runs, counts.Hits);
    }

    public async Task SaveProfileAsync(ScoringProfile profile, CancellationToken ct)
    {
        profile.Validate();
        await using var db = factory.CreateConnection();
        if (await db.ExecuteAsync(new CommandDefinition("""
            INSERT INTO ScoringProfiles SELECT @Version,@Json,@Utc
            WHERE @Version=(SELECT MAX(Version)+1 FROM ScoringProfiles)
            """, new { profile.Version, Json = JsonSerializer.Serialize(profile), Utc = clock.GetUtcNow().ToString("O") },
            cancellationToken: ct)) != 1)
            throw new InvalidOperationException("Phiên bản đã thay đổi. Vui lòng tải lại.");
    }

    private sealed record Write(ScoreTarget Target, string Kind, int? Version, string? Fingerprint,
        DateTimeOffset At, bool? Hit, object Value);

    public Task SaveDemandAsync(ScoreTarget target, DemandEvidence evidence, CancellationToken ct)
    {
        evidence.Validate(clock.GetUtcNow());
        return InsertAsync([new(target, "Demand", null, null, clock.GetUtcNow(), null, evidence)], ct);
    }

    public Task AppendAsync(ProductEvaluation e, CancellationToken ct) =>
        InsertAsync([new(e.Target, "AI", e.ProfileVersion, e.Fingerprint, e.EvaluatedUtc, e.FromCache, e)], ct);

    public Task AppendAsync(IReadOnlyList<ProductScore> scores, CancellationToken ct) =>
        InsertAsync(scores.Select(s => new Write(s.Target, "Score", s.ProfileVersion, s.Fingerprint, s.ScoredUtc, null, s)), ct);

    private async Task InsertAsync(IEnumerable<Write> entries, CancellationToken ct)
    {
        await using var db = factory.CreateConnection();
        await db.OpenAsync(ct);
        await using var tx = db.BeginTransaction();
        foreach (var row in entries)
        {
            ct.ThrowIfCancellationRequested();
            await db.ExecuteAsync(new CommandDefinition("""
                INSERT INTO ScoringHistory(ProductId,CandidateId,Kind,ProfileVersion,Fingerprint,CreatedUtc,CacheHit,Payload)
                VALUES (@Product,@Hunter,@Kind,@Version,@Fingerprint,@Utc,@Hit,@Json)
                """, new
                {
                    Product = row.Target.Hunter ? null : row.Target.Id,
                    Hunter = row.Target.Hunter ? row.Target.Id : null,
                    row.Kind, row.Version, row.Fingerprint, Utc = row.At.ToString("O"), row.Hit,
                    Json = JsonSerializer.Serialize(row.Value)
                }, tx, cancellationToken: ct));
        }
        ct.ThrowIfCancellationRequested();
        tx.Commit();
    }

    public async Task<(ProductScore[] Scores, ProductEvaluation[] Evaluations)> HistoryAsync(ScoreTarget target, CancellationToken ct)
    {
        await using var db = factory.CreateConnection();
        var rows = (await db.QueryAsync<Entry>(new CommandDefinition("""
            SELECT ProductId,CandidateId,Kind,Payload FROM ScoringHistory WHERE Kind<>'Demand' AND
            ((@Hunter=1 AND CandidateId=@Id) OR (@Hunter=0 AND (ProductId=@Id OR CandidateId IN
                (SELECT Id FROM ProductCandidates WHERE ImportedProductId=@Id)))) ORDER BY Id DESC
            """, target, cancellationToken: ct))).ToLookup(x => x.Kind);
        return (rows["Score"].Select(x => x.Read<ProductScore>()).ToArray(),
            rows["AI"].Select(x => x.Read<ProductEvaluation>()).ToArray());
    }
}
