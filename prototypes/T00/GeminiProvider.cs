using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace T00;

internal sealed class GeminiProvider : IAIProvider, IDisposable
{
    private readonly Vault vault;
    private readonly TimeProvider clock;
    private readonly HttpClient client;
    private LocalState State => vault.State;
    public string Name => "Gemini";

    public GeminiProvider(Vault vault, TimeProvider clock, HttpMessageHandler? testHandler = null)
    {
        this.vault = vault;
        this.clock = clock;
        client = new HttpClient(testHandler ?? new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false })
        {
            BaseAddress = new("https://generativelanguage.googleapis.com/v1beta/"),
            Timeout = TimeSpan.FromSeconds(45),
            MaxResponseContentBufferSize = 4 * 1024 * 1024
        };
    }

    public void Dispose() => client.Dispose();

    // Offer versioned general-purpose text models only. Exclude image, TTS, live, experimental and moving aliases.
    private static readonly Regex TextModel = new(
        @"\Agemini-(?<version>[0-9]+(?:\.[0-9]+)?)-(?<family>flash-lite|flash|pro)(?:-[0-9]{3})?\z",
        RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);

    public async Task<IReadOnlyList<string>> ListModelsAsync(CancellationToken ct)
    {
        HashSet<string> models = [];
        HashSet<string> pages = [];
        string? next = null;
        do
        {
            var path = "models?pageSize=1000";
            if (next != null) path += "&pageToken=" + Uri.EscapeDataString(next);
            var page = await SendAsync(path, null, null, 0, 0, ct);
            if (page.TryGetProperty("models", out var rows))
                foreach (var row in rows.EnumerateArray())
                {
                    var name = row.GetProperty("name").GetString();
                    if (name is not null && name.StartsWith("models/", StringComparison.Ordinal)
                        && TextModel.IsMatch(name[7..])
                        && row.TryGetProperty("supportedGenerationMethods", out var methods)
                        && methods.EnumerateArray().Any(m => m.GetString() == "generateContent"))
                        models.Add(name[7..]);
                }
            next = page.TryGetProperty("nextPageToken", out var token) ? token.GetString() : null;
            if (!string.IsNullOrEmpty(next) && (!pages.Add(next) || pages.Count > 32))
                throw new AiError("Invalid model pagination.");
        } while (!string.IsNullOrEmpty(next));

        return models.OrderBy(id => TextModel.Match(id).Groups["family"].Value switch
            { "flash-lite" => 0, "flash" => 1, _ => 2 })
            .ThenByDescending(id => decimal.Parse(TextModel.Match(id).Groups["version"].Value,
                System.Globalization.CultureInfo.InvariantCulture))
            .ThenBy(id => id, StringComparer.Ordinal).ToArray();
    }

    public async Task<JsonElement> GenerateJsonAsync(string model, JsonTask task, Limits limits, CancellationToken ct)
    {
        if (!TextModel.IsMatch(model) || task.MaxOutputTokens <= 0) throw new AiError("Invalid model or output limit.");
        limits.Validate();
        CheckBudget(limits, 1, task.MaxOutputTokens);
        var body = new
        {
            model = "models/" + model,
            contents = new[] { new { role = "user", parts = new[] { new { text = task.Prompt } } } },
            generationConfig = new
            {
                responseMimeType = "application/json", responseJsonSchema = task.Schema,
                maxOutputTokens = task.MaxOutputTokens
            }
        };
        var count = await SendAsync(body.model + ":countTokens", new { generateContentRequest = body }, null, 0, 0, ct);
        var input = count.GetProperty("totalTokens").GetInt32();
        if (input <= 0) throw new AiError("Invalid token count.");
        var response = await SendAsync(body.model + ":generateContent", body, limits, input, task.MaxOutputTokens, ct);
        if (!response.TryGetProperty("candidates", out var candidates) || candidates.GetArrayLength() != 1 ||
            !candidates[0].TryGetProperty("finishReason", out var stop) || stop.GetString() != "STOP")
            throw new AiError("Generation blocked or incomplete. No draft cached.");
        var parts = candidates[0].GetProperty("content").GetProperty("parts").EnumerateArray();
        var text = string.Concat(parts.Where(p => !p.TryGetProperty("thought", out var thought) || !thought.GetBoolean())
            .Select(p => p.GetProperty("text").GetString()));
        return JsonSerializer.Deserialize<JsonElement>(text);
    }

    private Daily Ready()
    {
        var usage = State.Today(clock.GetUtcNow());
        if (State.ApiKey == null) throw new AiError("No local key. Run key or setup.");
        if (usage.Exhausted) throw new AiError("Quota exhausted. AI paused until Pacific midnight.");
        if (State.RetryAt != null) throw new AiError($"AI paused. Retry after {State.RetryAt:u}.");
        return usage;
    }

    private void CheckBudget(Limits limits, int input, int output)
    {
        var usage = Ready();
        if (usage.Generations >= limits.DailyCalls || usage.Total + usage.Reserved + input + output > limits.DailyTokens)
            throw new AiError("AI paused. Daily generation or token budget insufficient.");
        if (State.Window.Count >= limits.Rpm || State.Window.Sum(a => (long)a.Input) + input > limits.Tpm)
            throw new AiError("AI paused. Check the one-minute request or input token budget.");
    }

    private async Task<JsonElement> SendAsync(string path, object? body, Limits? generation,
        int input, int output, CancellationToken ct)
    {
        for (int attempt = 0; ; attempt++)
        {
            ct.ThrowIfCancellationRequested();
            var usage = Ready();
            using var request = new HttpRequestMessage(body == null ? HttpMethod.Get : HttpMethod.Post, path);
            request.Headers.Add("x-goog-api-key", State.ApiKey);
            if (body != null) request.Content = JsonContent.Create(body);
            if (generation != null)
            {
                CheckBudget(generation, input, output);
                State.Window.Add(new(clock.GetUtcNow(), input));
                usage.Generations++;
                usage.Reserved += (long)input + output;
            }
            usage.Requests++;
            vault.Save(); // A crash or ambiguous timeout must not refund a potentially executed request.

            var delay = TimeSpan.FromSeconds((1 << attempt) + Random.Shared.NextDouble());
            try
            {
                using var response = await client.SendAsync(request, ct);
                var status = (int)response.StatusCode;
                var bytes = await response.Content.ReadAsByteArrayAsync(ct);
                if (response.IsSuccessStatusCode)
                {
                    var result = JsonSerializer.Deserialize<JsonElement>(bytes);
                    if (generation != null)
                    {
                        Account(result, usage, (long)input + output);
                        vault.Save();
                    }
                    return result;
                }

                if (status is 400 or 403 && KeyRejected(bytes))
                    throw new AiError("Gemini rejected the API key. Re-enter a valid Google AI Studio key locally.");
                var retry = response.Headers.RetryAfter;
                var wait = retry?.Delta ?? (retry?.Date - clock.GetUtcNow());
                if (status is 429 or 403 or 402)
                {
                    var failure = QuotaFailure.Read(bytes);
                    wait ??= failure.Delay;
                    if (status == 402 || failure.Daily || ((status == 429 || failure.Exhausted)
                        && !failure.PerMinute && wait == null))
                    {
                        usage.Exhausted = true;
                        vault.Save();
                        throw new AiError("Quota exhausted or unavailable. AI paused until Pacific midnight.");
                    }
                    if (status == 429 || failure.Exhausted)
                        wait ??= TimeSpan.FromMinutes(1);
                    else throw new AiError("Gemini denied access. Verify the key and project permissions.");
                }
                else if (status is not (408 or 500 or 502 or 503 or 504))
                    throw new AiError($"Gemini HTTP {status}. Check key, model and request.");
                if (wait > delay) delay = wait.Value;
            }
            catch (HttpRequestException) { /* Do not relay request details. */ }
            catch (OperationCanceledException) when (!ct.IsCancellationRequested) { /* Transport timeout. */ }

            State.RetryAt = clock.GetUtcNow() + delay;
            vault.Save();
            if (attempt >= 2 || delay > TimeSpan.FromSeconds(10))
                throw new AiError($"Temporary failure. AI paused until {State.RetryAt:u}.");
            await Task.Delay(delay, clock, ct);
        }
    }

    // Only return a fixed diagnostic. Provider messages and metadata may reflect credentials.
    private static bool KeyRejected(byte[] bytes)
    {
        try
        {
            var reply = JsonSerializer.Deserialize<JsonElement>(bytes);
            return reply.ValueKind == JsonValueKind.Object && reply.TryGetProperty("error", out var error)
                && error.ValueKind == JsonValueKind.Object && error.TryGetProperty("details", out var details)
                && details.ValueKind == JsonValueKind.Array && details.EnumerateArray().Any(d =>
                    d.ValueKind == JsonValueKind.Object && d.TryGetProperty("reason", out var reason)
                    && reason.ValueKind == JsonValueKind.String
                    && reason.GetString() is "API_KEY_INVALID" or "API_KEY_EXPIRED" or "API_KEY_REVOKED");
        }
        catch (JsonException) { return false; }
    }

    private static void Account(JsonElement root, Daily day, long reserved)
    {
        if (!root.TryGetProperty("usageMetadata", out var meta)) return;
        long Read(string name) => meta.TryGetProperty(name, out var n) ? Math.Max(0, n.GetInt64()) : 0;
        var total = Read("totalTokenCount");
        day.Input += Read("promptTokenCount");
        day.Output += Read("candidatesTokenCount");
        day.Thoughts += Read("thoughtsTokenCount");
        if (total > 0)
        {
            day.Total += total;
            day.Reserved -= reserved;
        }
    }
}

internal readonly record struct QuotaFailure(bool Daily, bool PerMinute, bool Exhausted, TimeSpan? Delay)
{
    public static QuotaFailure Read(byte[] body)
    {
        try
        {
            var error = JsonSerializer.Deserialize<JsonElement>(body).GetProperty("error");
            string detail = error.GetRawText().ToLowerInvariant();
            var daily = Regex.IsMatch(detail, @"per[_ ]?day|daily|\brpd\b|(?:limit|quotavalue)['""]?\s*[:,]\s*['""]?0\b");
            var minute = Regex.IsMatch(detail, @"per[_ ]?minute|per[_ ]?second|\b(rpm|tpm)\b");
            var exhausted = detail.Contains("resource_exhausted") || detail.Contains("quota_exceeded");
            var delay = Regex.Match(detail, @"""retrydelay""\s*:\s*""([0-9]{1,8}(?:\.[0-9]+)?)s""");
            return new(daily, minute, exhausted, delay.Success
                ? TimeSpan.FromSeconds(double.Parse(delay.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture))
                : null);
        }
        catch (Exception ex) when (ex is JsonException or KeyNotFoundException or InvalidOperationException)
        {
            return default;
        }
    }
}
