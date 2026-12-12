using System.Security.Cryptography;
using System.Text.Json;

namespace T00;

internal sealed record JsonTask(string Prompt, JsonElement Schema, int MaxOutputTokens);

internal interface IAIProvider
{
    string Name { get; }
    Task<IReadOnlyList<string>> ListModelsAsync(CancellationToken ct);
    Task<JsonElement> GenerateJsonAsync(string model, JsonTask task, Limits limits, CancellationToken ct);
}

internal sealed class AiEngine(IAIProvider provider, Vault vault, TimeProvider clock)
{
    private LocalState State => vault.State;
    private static readonly JsonTask Probe = new("Return a JSON object with ok set to true.",
        JsonSerializer.SerializeToElement(new
        {
            type = "object", properties = new { ok = new { type = "boolean" } },
            required = new[] { "ok" }, additionalProperties = false
        }), 512);

    // Discovery authenticates the key but does not establish Free Tier eligibility.
    public async Task<IReadOnlyList<string>> TestConnectionAsync(CancellationToken ct)
    {
        var models = await provider.ListModelsAsync(ct);
        if (models.Count == 0) throw new AiError("No eligible text models found.");
        return models;
    }

    public async Task SelectAsync(string model, Limits limits, bool freeConfirmed, CancellationToken ct)
    {
        limits.Validate();
        if (!freeConfirmed) throw new AiError("Check project, model and Free Tier in AI Studio first.");
        var today = State.Today(clock.GetUtcNow()).Date;
        var models = await TestConnectionAsync(ct);
        if (!models.Contains(model, StringComparer.Ordinal)) throw new AiError("Model unavailable.");
        var answer = await provider.GenerateJsonAsync(model, Probe, limits, ct);
        if (answer.ValueKind != JsonValueKind.Object || !answer.TryGetProperty("ok", out var ok) ||
            ok.ValueKind != JsonValueKind.True || answer.EnumerateObject().Count() != 1)
            throw new AiError("JSON probe failed.");
        State.Model = new(model, limits, today);
        State.Cache = null;
        vault.Save();
    }

    public async Task<JsonElement> DraftAsync(JsonTask task, Action<JsonElement> validate, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var now = clock.GetUtcNow();
        var usage = State.Today(now);
        var selected = State.Model ?? throw new AiError("Run setup to verify a Free Tier model.");
        var hash = Convert.ToHexString(SHA256.HashData(
            JsonSerializer.SerializeToUtf8Bytes(new { provider.Name, selected.Id, task })));
        if (State.Cache is { } hit && hit.Hash == hash)
        {
            validate(hit.Result);
            usage.Hits++;
            vault.Save();
            return hit.Result;
        }
        if (selected.VerifiedOn != usage.Date)
            throw new AiError("Recheck today's project limits with setup before generating.");
        var result = await provider.GenerateJsonAsync(selected.Id, task, selected.Limits, ct);
        validate(result);
        State.Cache = new(hash, result, now.AddMinutes(30));
        vault.Save();
        return result;
    }
}
