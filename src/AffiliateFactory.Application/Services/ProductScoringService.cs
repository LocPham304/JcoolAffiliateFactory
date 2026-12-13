using System.Security.Cryptography;
using System.Text.Json;
using AffiliateFactory.Core.Contracts;
using AffiliateFactory.Core.Entities;
using AffiliateFactory.Core.Enums;
using AffiliateFactory.Core.Validation;

namespace AffiliateFactory.Application.Services;

public sealed record ScoringInput(ScoreTarget Target, Product Product, AffiliateLink? Link, DemandEvidence? Demand)
{
    public EligibilityStatus Eligibility => Link?.EligibilityStatus ?? EligibilityStatus.Unverified;
}

public sealed record ScoringRow(ScoringInput Input, ProductScore? Last, ProductEvaluation? Evaluation, string Fingerprint)
{
    public bool Stale => Last != null && Last.Fingerprint != Fingerprint;
    public ProductScore? Current => Stale ? null : Last;
}

public sealed record ScoringSnapshot(ScoringProfile Profile, ScoringRow[] Rows, int AiRuns, int Hits)
{
    public int Scored => Rows.Count(r => r.Current != null);
    public int High => Rows.Count(r => r.Current?.Priority == Priority.High);
    public int Missing => Rows.Count(r => r.Current?.Priority == Priority.Insufficient);
    public int Stale => Rows.Count(r => r.Stale);
    public int Blocked => Rows.Count(r => r.Input.Eligibility == EligibilityStatus.Blocked);
}

public sealed class ProductScoringService(IAppRepository repository, IScoringStore store, TimeProvider clock)
{
    public Task<ScoringSnapshot> LoadAsync(CancellationToken ct = default) => Task.Run(async () =>
    {
        var state = await store.ReadAsync(ct);
        state.Profile.Validate();
        var links = (await repository.GetAllAffiliateLinksAsync(ct: ct)).ToLookup(x => x.ProductId);
        var candidates = await repository.GetProductCandidatesAsync(true, ct);
        var origins = candidates.Where(c => c.ImportedProductId != null).ToLookup(c => c.ImportedProductId);
        var now = clock.GetUtcNow();
        var rows = new List<ScoringRow>();

        void Add(ScoreTarget target, Product p, AffiliateLink? link, ScoreTarget? origin = null)
        {
            ct.ThrowIfCancellationRequested();
            var score = state.Scores.GetValueOrDefault(target);
            var demand = state.Demand.GetValueOrDefault(target);
            var evaluation = state.Evaluations.GetValueOrDefault(target);
            if (origin != null)
            {
                score ??= state.Scores.GetValueOrDefault(origin);
                demand ??= state.Demand.GetValueOrDefault(origin);
                evaluation ??= state.Evaluations.GetValueOrDefault(origin);
            }
            var input = new ScoringInput(target, p, link, demand);
            rows.Add(new(input, score, evaluation, Fingerprint(input, state.Profile, now)));
        }

        foreach (var p in await repository.GetProductsAsync(ct: ct))
        {
            // Evaluate one explicit D04 link. Never merge eligibility from one link with a rate from another.
            var link = links[p.Id].OrderByDescending(l => l.EligibilityStatus == EligibilityStatus.Confirmed)
                .ThenByDescending(l => l.VerificationStatus == AffiliateVerificationStatus.ProviderVerified)
                .ThenByDescending(l => l.UpdatedUtc).ThenBy(l => l.Id, StringComparer.Ordinal).FirstOrDefault();
            var origin = origins[p.Id].FirstOrDefault();
            Add(new(p.Id, false), p, link, origin == null ? null : new(origin.Id, true));
        }
        foreach (var c in candidates.Where(c => c.CandidateStatus is CandidateStatus.New or CandidateStatus.NeedsMetadata or CandidateStatus.ReadyForReview))
        {
            var p = new Product(c.Id, c.CanonicalProductKey, c.Marketplace, c.OriginalUrl, c.ProductTitle, c.Category,
                c.ImageReference, c.MetadataVerificationStatus, null, c.CreatedUtc, c.UpdatedUtc, c.Description,
                c.CurrentPriceVnd, c.OriginalPriceVnd, c.ShopName, c.Specifications, null, c.SourceProvider, c.LastVerifiedAtUtc);
            Add(new(c.Id, true), p, c.AffiliateUrl == null ? null : new AffiliateLink(c.Id, p.Id, c.SourceProvider,
                c.OriginalUrl, c.AffiliateUrl, c.CommissionRate, c.EstimatedCommissionVnd, AttributionStatus.ManualOnly,
                EligibilityStatus.Blocked, c.CreatedUtc, c.UpdatedUtc));
        }
        return new ScoringSnapshot(state.Profile, rows.ToArray(), state.AiRuns, state.Hits);
    }, ct);

    public Task<int> RecalculateAsync(IReadOnlySet<ScoreTarget>? selection, CancellationToken ct = default) => Task.Run(async () =>
    {
        var snapshot = await LoadAsync(ct);
        var now = clock.GetUtcNow();
        var changes = new List<ProductScore>();
        foreach (var row in snapshot.Rows)
        {
            ct.ThrowIfCancellationRequested();
            if (row.Current == null && (selection == null || selection.Contains(row.Input.Target)))
                changes.Add(Calculate(row.Input, snapshot.Profile, now));
        }
        if (changes.Count != 0) await store.AppendAsync(changes, ct);
        return changes.Count;
    }, ct);

    private static bool Fresh(DateTimeOffset? time, ScoringProfile profile, DateTimeOffset now) =>
        time.HasValue && time <= now && time >= now.AddDays(-profile.FreshDays);

    public static string Fingerprint(ScoringInput x, ScoringProfile profile, DateTimeOffset now) =>
        Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new
        {
            rules = 1, profile, x.Target, x.Product, x.Link, x.Demand,
            priceFresh = Fresh(x.Product.LastVerifiedUtc, profile, now),
            linkFresh = Fresh(x.Link?.LastVerifiedUtc, profile, now),
            demandFresh = Fresh(x.Demand?.ObservedUtc, profile, now)
        })));

    public static ProductScore Calculate(ScoringInput input, ScoringProfile profile, DateTimeOffset now)
    {
        profile.Validate();
        var p = input.Product;
        var parts = new List<ScoreBreakdown>();
        void Add(Criterion criterion, decimal? share, string explanation, string source, DateTimeOffset? at,
            string verification, string? warning = null)
        {
            var weight = profile.Weights[(int)criterion];
            int? points = share.HasValue ? (int)Math.Round(share.Value * weight, MidpointRounding.AwayFromZero) : null;
            parts.Add(new(criterion, weight, points, explanation, new(source, at, verification, warning)));
        }

        var verified = p.MetadataStatus == MetadataStatus.ManualVerified && Fresh(p.LastVerifiedUtc, profile, now);
        var price = verified && p.CurrentPriceVnd > 0 ? p.CurrentPriceVnd : null;
        var l = input.Link;
        decimal? gross = null;
        if (l is { EligibilityStatus: EligibilityStatus.Confirmed, VerificationStatus: AffiliateVerificationStatus.ProviderVerified,
            IsArchived: false, CommissionPercent: null or (>= 0 and <= 100), EstimatedCommissionVnd: null or >= 0 }
            && !string.IsNullOrWhiteSpace(l.ConvertedUrl) && Fresh(l.LastVerifiedUtc, profile, now)
            && l.AttributionStatus != AttributionStatus.Blocked &&
            !l.ProviderName.Replace(".", "").Contains("muasampro", StringComparison.OrdinalIgnoreCase))
        {
            var estimate = DomainValidation.CalculateCommission(price, l.CommissionPercent, l.EstimatedCommissionVnd);
            gross = estimate.ProviderReportedEstimatedVnd ?? estimate.EstimatedGrossCommissionVnd;
        }
        Add(Criterion.Commission, gross == null ? null : Math.Min(1, gross.Value / 20000m),
            gross == null ? "Chỉ tính khi có quyền và nguồn xác minh cho đơn bên thứ ba." :
            $"Gộp {gross:N0} đ / mốc 20.000 đ · tỷ lệ {l!.CommissionPercent?.ToString() ?? "?"}%. Chưa phải thực nhận.",
            l == null ? "D04" : $"{l.ProviderName} · {l.Id}", l?.LastVerifiedUtc,
            gross == null ? "Chưa đủ căn cứ" : "Nhà cung cấp",
            gross == null ? "Thiếu quyền, xác minh còn hạn hoặc ước tính gộp hợp lệ." : null);

        var d = input.Demand;
        var metrics = new List<decimal>();
        if (d is { Verified: true, Sales: not < 0, Reviews: not < 0, ObservedRequests: not < 0, Rating: not (< 0 or > 5) }
            && !string.IsNullOrWhiteSpace(d.Source) && Fresh(d.ObservedUtc, profile, now))
        {
            if (d.Sales is int sales) metrics.Add(Math.Min(1, sales / 100m));
            if (d.Reviews is int reviews) metrics.Add(Math.Min(1, reviews / 20m));
            if (d.ObservedRequests is int requests) metrics.Add(Math.Min(1, requests / 10m));
        }
        var known = metrics.Count != 0;
        Add(Criterion.Demand, known ? metrics.Max() : null,
            known ? $"Mức cao nhất · bán {d!.Sales?.ToString() ?? "?"}/100 · đánh giá {d.Reviews?.ToString() ?? "?"}/20 · hỏi mua {d.ObservedRequests?.ToString() ?? "?"}/10. Sao chỉ tham khảo."
                  : "Cần số bán, đánh giá hoặc lượt hỏi mua. Sao riêng lẻ chưa đủ.",
            d?.Source ?? "Người vận hành", d?.ObservedUtc, known ? "Đã rà soát" : "Chưa đủ căn cứ",
            known ? null : "Thiếu quan sát đã xác minh còn hạn.");

        var inBand = profile.Bands.Any(b => price >= b.Min && price <= b.Max);
        var discount = price.HasValue && p.OriginalPriceVnd > price
            ? $" · gốc {p.OriginalPriceVnd:N0} đ, giảm {100 * (1 - price / p.OriginalPriceVnd):N1}%" : "";
        Add(Criterion.Price, price == null ? null : inBand ? 1 : 0,
            price == null ? $"Chỉ dùng giá hiện tại đã rà soát trong {profile.FreshDays} ngày." :
            $"{price:N0} đ · {(inBand ? "trong" : "ngoài")} khoảng mục tiêu{discount}.",
            p.MetadataSource, p.LastVerifiedUtc, price != null ? "Đã rà soát" : "Chưa đủ căn cứ",
            price == null ? "Giá thiếu, không hợp lệ, chưa xác minh hoặc đã cũ." :
            p.OriginalPriceVnd <= 0 || p.OriginalPriceVnd < price ? "Bỏ qua giá gốc bất hợp lý." : null);

        static bool Has(string? value) => !string.IsNullOrWhiteSpace(value);
        var fields = new (string Label, bool Known)[] { ("tên", Has(p.Title)), ("mô tả", Has(p.Description)),
            ("thông số", Has(p.Specifications)), ("ảnh", Has(p.ImageUrl) || p.LocalImagePaths?.Count > 0),
            ("danh mục", Has(p.Category)), ("giá", p.CurrentPriceVnd > 0), ("shop", Has(p.ShopName)) };
        var content = fields.Take(4).Count(f => f.Known);
        Add(Criterion.Content, Has(p.Title) ? content / 4m : null, $"{content}/4 mục · tên, mô tả, thông số, ảnh tham chiếu.",
            p.MetadataSource, p.UpdatedUtc, "Ước lượng", Has(p.Title) ? null : "Cần tên sản phẩm.");
        var match = profile.Audiences.FirstOrDefault(a => p.Category?.Contains(a.Category, StringComparison.OrdinalIgnoreCase) == true);
        Add(Criterion.Audience, !Has(p.Category) ? null : match != null ? 1 : 0,
            match == null ? "Chưa khớp từ khóa danh mục." : $"{match.Category} → {match.Audience}",
            $"Quy tắc v{profile.Version}", p.UpdatedUtc, "Ước lượng", Has(p.Category) ? null : "Thiếu danh mục.");
        var count = fields.Count(f => f.Known);
        Add(Criterion.Metadata, count / 7m, $"Có {count}/7 trường, chưa phản ánh độ chính xác.",
            p.MetadataSource, p.UpdatedUtc, "Kiểm kê", count == 7 ? null :
            "Thiếu " + string.Join(", ", fields.Where(f => !f.Known).Select(f => f.Label)));

        var confirmed = parts.Sum(x => x.Points ?? 0);
        var coverage = parts.Where(x => x.Points.HasValue).Sum(x => x.Weight);
        var priority = coverage < profile.MinimumCoverage || !Has(p.Title) ? Priority.Insufficient :
            confirmed >= profile.High && coverage >= 80 && price != null && known ? Priority.High :
            confirmed >= profile.Promising ? Priority.Promising : Priority.Low;
        return new(input.Target, profile.Version, Fingerprint(input, profile, now), now, parts.ToArray(),
            confirmed, confirmed + 100 - coverage, coverage, priority, input.Eligibility, gross);
    }
}
