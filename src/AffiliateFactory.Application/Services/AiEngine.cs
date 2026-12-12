using System.Security.Cryptography;
using System.Text.Json;
using AffiliateFactory.Core.Contracts;

namespace AffiliateFactory.Application.Services;

public sealed class AiEngine(IAIProvider provider, IAiStateStore stateStore, TimeProvider clock)
{
    private static readonly JsonTask Probe = new(
        "Return a JSON object with ok set to true.",
        JsonSerializer.SerializeToElement(new
        {
            type = "object",
            properties = new { ok = new { type = "boolean" } },
            required = new[] { "ok" },
            additionalProperties = false
        }),
        512);

    public async Task<IReadOnlyList<string>> TestConnectionAsync(CancellationToken ct)
    {
        var models = await provider.ListModelsAsync(ct);
        if (models.Count == 0)
            throw new AiError("Không tìm thấy model văn bản phù hợp.");
        return models;
    }

    public async Task SelectAsync(string model, AiLimits limits, bool freeConfirmed, CancellationToken ct)
    {
        limits.Validate();
        if (limits.DailyCalls > AiLimits.DefaultInternalDailyCalls || limits.DailyTokens > AiLimits.DefaultInternalDailyTokens)
            throw new AiError("Trần thử nghiệm nội bộ không được vượt quá 20 lượt tạo và 50.000 token/ngày.");
        if (!freeConfirmed)
            throw new AiError("Cần xác nhận đúng dự án, model và gói Free Tier trên Google AI Studio trước khi lưu.");

        var state = stateStore.ReadState();
        var today = state.Today(clock.GetUtcNow()).Date;
        var models = await TestConnectionAsync(ct);
        if (!models.Contains(model, StringComparer.Ordinal))
            throw new AiError("Model không khả dụng trong danh sách hiện tại.");

        var answer = await provider.GenerateJsonAsync(model, Probe, limits, ct);
        if (answer.ValueKind != JsonValueKind.Object ||
            !answer.TryGetProperty("ok", out var ok) ||
            ok.ValueKind != JsonValueKind.True ||
            answer.EnumerateObject().Count() != 1)
        {
            throw new AiError("Kiểm thử JSON probe thất bại.");
        }

        state = stateStore.ReadState();
        state.Model = new AiModelSelection(model, limits, today);
        state.Cache = null;
        stateStore.SaveState(state);
    }

    public async Task<JsonElement> DraftAsync(JsonTask task, Action<JsonElement> validate, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var now = clock.GetUtcNow();
        var state = stateStore.ReadState();
        var usage = state.Today(now);
        var selected = state.Model ?? throw new AiError("Chưa xác minh model Free Tier. Vui lòng thiết lập model trước.");
        if (selected.Limits.DailyCalls > AiLimits.DefaultInternalDailyCalls ||
            selected.Limits.DailyTokens > AiLimits.DefaultInternalDailyTokens)
        {
            throw new AiError("Giới hạn nội bộ vượt quá 20 lượt tạo hoặc 50.000 token/ngày.");
        }

        var hash = Convert.ToHexString(SHA256.HashData(
            JsonSerializer.SerializeToUtf8Bytes(new { provider.Name, selected.Id, task })));

        if (state.Cache is { } hit && hit.Hash == hash && hit.ExpiresUtc > now)
        {
            validate(hit.Result);
            usage.Hits++;
            stateStore.SaveState(state);
            return hit.Result;
        }

        if (selected.VerifiedOnPacificDate != usage.Date)
            throw new AiError("Đã sang ngày Pacific mới. Cần xác nhận lại hạn mức dự án trước khi sinh nội dung.");

        var result = await provider.GenerateJsonAsync(selected.Id, task, selected.Limits, ct);
        validate(result);

        state = stateStore.ReadState();
        state.Cache = new AiCacheEntry(hash, result, now.AddMinutes(30));
        stateStore.SaveState(state);
        return result;
    }
}
