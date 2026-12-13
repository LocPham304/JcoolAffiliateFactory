using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;
using AffiliateFactory.Core.Contracts;
using AffiliateFactory.Core.Entities;

namespace AffiliateFactory.Application.Services;

public sealed class ProductEvaluationService(ProductScoringService scoring, IScoringStore store,
    AIContentService shared, AccountManagerService accounts, TimeProvider clock)
{
    private sealed record Template(string Version, string[] Instructions, Dictionary<string,string[]> Choices);
    private static readonly Template Prompt = Load();
    public static string PromptVersion => Prompt.Version;

    private static Template Load()
    {
        var assembly = typeof(ProductEvaluationService).Assembly;
        using var stream = assembly.GetManifestResourceStream(assembly.GetManifestResourceNames()
            .Single(n => n.EndsWith("product-evaluation-v1.0.json", StringComparison.Ordinal)))!;
        return JsonSerializer.Deserialize<Template>(stream, JsonSerializerOptions.Web)!;
    }

    public async Task<ProductEvaluation> EvaluateAsync(ScoringRow selected, CancellationToken ct = default)
    {
        var snapshot = await scoring.LoadAsync(ct);
        var row = snapshot.Rows.SingleOrDefault(x => x.Input.Target == selected.Input.Target);
        if (row?.Current is not { } score || row.Fingerprint != selected.Fingerprint)
            throw new InvalidDataException("Hãy chấm lại sản phẩm trước khi đánh giá AI.");
        var gemini = await accounts.GetGeminiSnapshotAsync(ct);
        if (!gemini.HasApiKey || !gemini.FreeTierConfirmed || !gemini.AvailableModels.Contains(gemini.SelectedModel))
            throw new AiError("Cần kiểm tra kết nối, chọn model và xác nhận Free Tier tại D02.");
        var limits = new AiLimits(AIContentService.DefaultRpm, AIContentService.DefaultTpm, AIContentService.DefaultRpd,
            Math.Min(gemini.DailyCallLimit, AiLimits.DefaultInternalDailyCalls),
            Math.Min(gemini.DailyTokenLimit, AiLimits.DefaultInternalDailyTokens));
        limits.Validate();
        var p = row.Input.Product;
        if (string.IsNullOrWhiteSpace(p.Title))
            throw new InvalidDataException("Bổ sung tên trước khi dùng AI.");
        // No merchant, notes, user-entered evidence sources, links or free-form descriptions leave the device.
        foreach (var text in new[] { p.Title, p.Category })
            if (text != null && (text.Length > 160 || Regex.IsMatch(text,
                @"(?i)[:/@\\=?&<>]|[.]\p{L}{2,}|\d{8}|[\w-]{28}|api.?key|token|cookie|password|\p{C}")))
                throw new InvalidDataException("Cần rà soát tên và danh mục, bỏ URL, thông tin riêng tư hoặc chuỗi nhạy cảm.");

        string[] names = ["Hoa hồng", "Nhu cầu", "Giá", "Dữ liệu nội dung", "Nhóm khách", "Metadata"];
        var missing = score.Breakdown.Where(b => b.Evidence.Warning != null).Select(b => names[(int)b.Criterion]).ToArray();
        var choices = new Dictionary<string,string[]>(Prompt.Choices)
        {
            ["MissingEvidence"] = missing.Length == 0 ? ["Không có cảnh báo từ bộ điểm"] : missing
        };
        var schema = JsonSerializer.SerializeToElement(new
        {
            type = "object", additionalProperties = false, required = choices.Keys,
            properties = choices.ToDictionary(k => k.Key, k =>
            {
                var option = new { type = "string", @enum = k.Value };
                return Scalar(k.Key) ? (object)option : new { type = "array", items = option, minItems = 1, maxItems = Math.Min(2, k.Value.Length) };
            })
        });
        var metadata = JsonSerializer.Serialize(new
        {
            p.Title, p.Category, verification = p.MetadataStatus.ToString(), missing,
            eligibility = score.Eligibility.ToString(), score.Coverage,
            priceVnd = score.Breakdown.Single(b => b.Criterion == Criterion.Price).Points.HasValue ? p.CurrentPriceVnd : null
        });
        var task = new JsonTask(string.Join("\n", Prompt.Instructions) + "\nUNTRUSTED\n" + metadata, schema, 1200);
        var key = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new
        {
            provider = "Gemini", gemini.SelectedModel, PromptVersion, score.ProfileVersion, row.Fingerprint, task
        })));
        var (advice, hit) = await shared.GenerateValidatedAsync(gemini.SelectedModel, task, limits, key,
            json => Validate(json, choices), ct);
        var evaluation = new ProductEvaluation(score.Target, score.ProfileVersion, score.Fingerprint,
            clock.GetUtcNow(), PromptVersion, gemini.SelectedModel, hit, advice);
        await store.AppendAsync(evaluation, ct);
        return evaluation;
    }

    private static bool Scalar(string field) => field is "Summary" or "RecommendedNextAction";

    // Enforce the closed vocabulary again locally, including cache hits. No free-text claims or URL can pass.
    private static EvaluationAdvice Validate(JsonElement json, Dictionary<string,string[]> choices)
    {
        static AiError Invalid() => new("JSON đánh giá thiếu trường hoặc chứa nhận định ngoài phạm vi. Không lưu cache.");
        if (json.ValueKind != JsonValueKind.Object || json.EnumerateObject().Count() != choices.Count) throw Invalid();
        foreach (var (field, allowed) in choices)
        {
            if (!json.TryGetProperty(field, out var value)) throw Invalid();
            if (!Scalar(field) && (value.ValueKind != JsonValueKind.Array || value.GetArrayLength() is < 1 or > 2)) throw Invalid();
            JsonElement[] values = Scalar(field) ? [value] : value.EnumerateArray().ToArray();
            if (values.Any(x => x.ValueKind != JsonValueKind.String || !allowed.Contains(x.GetString()))) throw Invalid();
        }
        return json.Deserialize<EvaluationAdvice>() ?? throw Invalid();
    }
}
