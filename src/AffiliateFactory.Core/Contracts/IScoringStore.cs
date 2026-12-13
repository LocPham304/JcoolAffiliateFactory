using AffiliateFactory.Core.Entities;

namespace AffiliateFactory.Core.Contracts;

public interface IScoringStore
{
    Task<ScoreState> ReadAsync(CancellationToken ct);
    Task SaveProfileAsync(ScoringProfile profile, CancellationToken ct);
    Task SaveDemandAsync(ScoreTarget target, DemandEvidence evidence, CancellationToken ct);
    Task AppendAsync(IReadOnlyList<ProductScore> scores, CancellationToken ct);
    Task AppendAsync(ProductEvaluation evaluation, CancellationToken ct);
    Task<(ProductScore[] Scores, ProductEvaluation[] Evaluations)> HistoryAsync(ScoreTarget target, CancellationToken ct);
}
