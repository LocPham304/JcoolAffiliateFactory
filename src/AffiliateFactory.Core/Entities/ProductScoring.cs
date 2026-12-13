using AffiliateFactory.Core.Enums;

namespace AffiliateFactory.Core.Entities;

public sealed record ScoreTarget(string Id, bool Hunter);
public sealed record PriceBand(decimal Min, decimal Max);
public sealed record AudienceRule(string Audience, string Category);
public sealed record ScoringProfile(int Version, int[] Weights, PriceBand[] Bands, AudienceRule[] Audiences,
    int High = 75, int Promising = 45, int MinimumCoverage = 60, int FreshDays = 30,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    string[]? Labels = null)
{
    public static string[] DefaultLabels => ["Thiếu dữ liệu", "Thấp", "Tiềm năng", "Cao"];
    public static ScoringProfile Default => new(1, [30,25,15,15,10,5], [new(50000,500000)],
        [new("Sinh viên","học tập"), new("Văn phòng","văn phòng"), new("Yêu công nghệ","công nghệ"),
         new("Gia đình","gia dụng"), new("Tiết kiệm","giá rẻ"), new("Tiêu dùng chung","thời trang")]);

    public void Validate()
    {
        if (Version <= 0 || Weights.Length != 6 || Weights.Any(x => x is < 0 or > 100) || Weights.Sum() != 100)
            throw new InvalidDataException("Cần sáu trọng số không âm, tổng đúng 100.");
        if (Labels != null && (Labels.Length != 4 || Labels.Any(string.IsNullOrWhiteSpace) ||
            Labels.Distinct(StringComparer.OrdinalIgnoreCase).Count() != 4))
            throw new InvalidDataException("Bốn nhãn ưu tiên phải khác nhau và không trống.");
        if (Bands.Length == 0 || Bands.Any(b => b.Min <= 0 || b.Max < b.Min))
            throw new InvalidDataException("Nhập khoảng giá dương theo thứ tự thấp đến cao.");
        if (Audiences.Length == 0 || Audiences.Any(a => string.IsNullOrWhiteSpace(a.Audience) || string.IsNullOrWhiteSpace(a.Category)))
            throw new InvalidDataException("Nhập nhóm khách và từ khóa danh mục.");
        if (High > 100 || Promising < 1 || High <= Promising || MinimumCoverage is < 50 or > 100 || FreshDays is < 1 or > 365)
            throw new InvalidDataException("0 < Tiềm năng < Cao ≤ 100. Độ phủ tối thiểu 50–100%. Hạn dữ liệu 1–365 ngày.");
    }
}

public sealed record DemandEvidence(int? Sales, int? Reviews, decimal? Rating, int? ObservedRequests,
    string Source, DateTimeOffset? ObservedUtc, bool Verified)
{
    public void Validate(DateTimeOffset now)
    {
        if (Sales < 0 || Reviews < 0 || Rating is < 0 or > 5 || ObservedRequests < 0 || ObservedUtc > now ||
            Verified && (ObservedUtc == null || string.IsNullOrWhiteSpace(Source)))
            throw new InvalidDataException("Kiểm tra nguồn, thời điểm, số liệu không âm và sao từ 0 đến 5.");
    }
}

public enum Priority { Insufficient, Low, Promising, High }
public enum Criterion { Commission, Demand, Price, Content, Audience, Metadata }
public sealed record ScoringEvidence(string Source, DateTimeOffset? AtUtc, string Verification, string? Warning);
public sealed record ScoreBreakdown(Criterion Criterion, int Weight, int? Points, string Explanation, ScoringEvidence Evidence);
public sealed record ProductScore(ScoreTarget Target, int ProfileVersion, string Fingerprint, DateTimeOffset ScoredUtc,
    ScoreBreakdown[] Breakdown, int Confirmed, int Possible, int Coverage, Priority Priority,
    EligibilityStatus Eligibility, decimal? GrossVnd);
public sealed record EvaluationAdvice(string Summary, string[] TargetAudiences, string[] CustomerNeeds, string[] UseCases,
    string[] ContentAngles, string[] PurchaseObjections, string[] MissingEvidence, string[] RiskWarnings, string RecommendedNextAction);
public sealed record ProductEvaluation(ScoreTarget Target, int ProfileVersion, string Fingerprint, DateTimeOffset EvaluatedUtc,
    string PromptVersion, string Model, bool FromCache, EvaluationAdvice Advice);
public sealed record ScoreState(ScoringProfile Profile, Dictionary<ScoreTarget,DemandEvidence> Demand,
    Dictionary<ScoreTarget,ProductScore> Scores, Dictionary<ScoreTarget,ProductEvaluation> Evaluations, int AiRuns, int Hits);
