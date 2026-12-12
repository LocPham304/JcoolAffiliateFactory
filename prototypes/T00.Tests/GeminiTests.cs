using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Xunit;

namespace T00.Tests;

public sealed class GeminiTests : IDisposable
{
    private readonly DirectoryInfo folder = Directory.CreateTempSubdirectory("jcool-t00-");
    private readonly string sentinel = Convert.ToHexString(RandomNumberGenerator.GetBytes(24));
    private readonly TestTime clock = new();
    private readonly Stub server = new();
    private readonly Vault vault;
    private readonly GeminiProvider provider;
    private readonly AiEngine engine;
    private const string Model = "gemini-8.1-flash-lite";
    private static readonly Limits Budget = new(10, 20000, 50, 6, 20000);
    private static readonly object Catalog = new
    {
        models = new[] { new { name = "models/" + Model, supportedGenerationMethods = new[] { "generateContent" } } }
    };

    public GeminiTests()
    {
        vault = new(folder.FullName);
        vault.State.SetKey(sentinel);
        server.ExpectedKey = sentinel;
        provider = new(vault, clock, server);
        engine = new(provider, vault, clock);
    }

    [Fact]
    public void DpapiRestoresExclusiveStateAndLogoutForgetsKey()
    {
        vault.State.Usage.Generations = 1;
        vault.Save();
        Assert.Throws<IOException>(() => new Vault(folder.FullName));
        vault.Dispose();
        var file = Path.Combine(folder.FullName, "state.dpapi");
        Assert.DoesNotContain(sentinel, Encoding.UTF8.GetString(File.ReadAllBytes(file)));
        using (var reopened = new Vault(folder.FullName))
        {
            Assert.True(reopened.State.ApiKey == sentinel);
            reopened.State.SetKey(null);
            reopened.Save();
        }
        using var after = new Vault(folder.FullName);
        Assert.Null(after.State.ApiKey);
        Assert.Equal(1, after.State.Usage.Generations);
    }

    [Fact]
    public async Task ListsEligibleModelsAcrossPagesWithoutSelectingOrGenerating()
    {
        server.Add(new
        {
            models = new[] { "gemini-9-pro", "gemini-9-flash", "gemini-9-flash-tts", "gemini-9-flash-image",
                "gemini-9-flash-preview", "gemini-9-flash-live", "../malicious", "gemini-8-flash-lite" }
                .Select(s => new { name = "models/" + s, supportedGenerationMethods =
                    new[] { s == "gemini-8-flash-lite" ? "countTokens" : "generateContent" } }),
            nextPageToken = "+&"
        });
        server.Add(Catalog);
        Assert.Equal([Model, "gemini-9-flash", "gemini-9-pro"], await engine.TestConnectionAsync(default));
        Assert.Contains("pageToken=%2B%26", server.Paths.Last());
        Assert.Null(vault.State.Model);
        Assert.Equal(0, vault.State.Usage.Generations);
    }

    [Fact]
    public async Task RequiresFreeConfirmationQuotaMembershipAndValidProbe()
    {
        await Assert.ThrowsAsync<AiError>(() => engine.SelectAsync(Model, Budget, false, default));
        await Assert.ThrowsAsync<AiError>(() => engine.SelectAsync(Model, Budget with { Rpd = 0 }, true, default));
        await Assert.ThrowsAsync<AiError>(() => Draft());
        Assert.Empty(server.Paths);
        server.Add(Catalog);
        await Assert.ThrowsAsync<AiError>(() => engine.SelectAsync("gemini-7-pro", Budget, true, default));
        server.Add(Catalog);
        server.Generate(new { ok = false });
        await Assert.ThrowsAsync<AiError>(() => engine.SelectAsync(Model, Budget, true, default));
        Assert.Null(vault.State.Model);
        Assert.Equal(30, vault.State.Usage.Total);
    }

    [Fact]
    public async Task CountsProbeAndGenerationAndCachesOnlyValidatedJson()
    {
        await Select();
        server.Generate(CopyDemo.Fixture);
        await Draft();
        var day = vault.State.Usage;
        Assert.Equal(5, day.Requests);
        Assert.Equal(2, day.Generations);
        Assert.Equal((20, 30, 10, 60, 0), (day.Input, day.Output, day.Thoughts, day.Total, day.Reserved));
        await Draft();
        Assert.Equal(1, day.Hits);
        Assert.Equal(5, server.Paths.Count);
        clock.Advance(TimeSpan.FromMinutes(31));
        server.Generate(new { injected = "invented discount" });
        await Assert.ThrowsAsync<AiError>(() => Draft());
        Assert.Null(vault.State.Cache);
        Assert.Equal(90, day.Total);
    }

    [Fact]
    public async Task DailyQuotaOutranksRetryDelayPersistsUntilPacificReset()
    {
        await Select();
        server.Add(new { totalTokens = 10 });
        server.Add(new { error = new { status = "RESOURCE_EXHAUSTED", details = new object[]
            { new { quotaId = "GenerateRequestsPerDayPerProjectPerModel-FreeTier" }, new { retryDelay = "1s" } } } }, 429);
        await Assert.ThrowsAsync<AiError>(() => Draft());
        await Assert.ThrowsAsync<AiError>(() => engine.TestConnectionAsync(default));
        Assert.Equal(5, server.Paths.Count);
        vault.Dispose();
        using var reopened = new Vault(folder.FullName);
        Assert.True(reopened.State.Today(clock.GetUtcNow()).Exhausted);
        clock.Advance(TimeSpan.FromHours(19)); // 04:00 PST to 23:00 PST
        Assert.True(reopened.State.Today(clock.GetUtcNow()).Exhausted);
        clock.Advance(TimeSpan.FromHours(1));
        Assert.False(reopened.State.Today(clock.GetUtcNow()).Exhausted);
        Assert.Equal(0, reopened.State.Usage.Generations);
    }

    [Fact]
    public async Task MinuteRateLimitPausesThenRecovers()
    {
        server.Add(new { error = new { details = new[] { new { retryDelay = "36s" } } } }, 429);
        await Assert.ThrowsAsync<AiError>(() => engine.TestConnectionAsync(default));
        await Assert.ThrowsAsync<AiError>(() => engine.TestConnectionAsync(default));
        Assert.Single(server.Paths);
        clock.Advance(TimeSpan.FromSeconds(37));
        server.Add(Catalog);
        await engine.TestConnectionAsync(default);
        Assert.Equal(2, server.Paths.Count);
    }

    [Fact]
    public async Task TemporaryFailureRetriedAndAmbiguousUsageRemainsReserved()
    {
        await Select();
        server.Add(new { totalTokens = 10 });
        server.Add(new { }, 503);
        server.Add(Stub.Result(CopyDemo.Fixture));
        await Draft();
        Assert.Equal(3, vault.State.Usage.Generations);
        Assert.Equal(2058, vault.State.Usage.Reserved);
        Assert.Equal(60, vault.State.Usage.Total);
    }

    [Fact]
    public async Task MissingUsageKeepsReservationAndIncompleteJsonIsNeverCached()
    {
        await Select();
        server.Add(new { totalTokens = 10 });
        server.Add(new { candidates = new[] { new { finishReason = "MAX_TOKENS" } } });
        await Assert.ThrowsAsync<AiError>(() => Draft());
        Assert.Equal(2058, vault.State.Usage.Reserved);
        Assert.Null(vault.State.Cache);
        server.Add(new { totalTokens = 10 });
        server.Add(new { candidates = new[] { new { finishReason = "STOP",
            content = new { parts = new[] { new { text = "{" } } } } } });
        await Assert.ThrowsAnyAsync<JsonException>(() => Draft());
        Assert.Null(vault.State.Cache);
    }

    [Fact]
    public async Task CacheReopensOfflineAndKeyRotationInvalidatesIt()
    {
        await Select();
        server.Generate(CopyDemo.Fixture);
        await Draft();
        vault.Dispose();
        using var reopened = new Vault(folder.FullName);
        var restored = new AiEngine(provider, reopened, clock);
        await restored.DraftAsync(CopyDemo.Job, CopyDemo.Validate, default);
        Assert.Equal(1, reopened.State.Usage.Hits);
        reopened.State.SetKey("unrelated-fixture");
        Assert.Null(reopened.State.Cache);
        Assert.Null(reopened.State.Model);
        Assert.Equal(2, reopened.State.Usage.Generations);
    }

    [Fact]
    public async Task Unknown429FailsClosedAndRetryAfterIsRespected()
    {
        server.Throttle(TimeSpan.FromMinutes(3));
        await Assert.ThrowsAsync<AiError>(() => engine.TestConnectionAsync(default));
        Assert.True(vault.State.RetryAt > clock.GetUtcNow().AddMinutes(2));
        clock.Advance(TimeSpan.FromMinutes(4));
        server.Add(new { error = new { } }, 429);
        await Assert.ThrowsAsync<AiError>(() => engine.TestConnectionAsync(default));
        Assert.True(vault.State.Usage.Exhausted);
    }

    [Fact]
    public async Task NeverEchoesProviderErrorOrRetriesAuthentication()
    {
        server.Add(new { error = new { message = sentinel } }, 403);
        var error = await Assert.ThrowsAsync<AiError>(() => engine.TestConnectionAsync(default));
        Assert.DoesNotContain(sentinel, error.ToString());
        Assert.Single(server.Paths);
    }

    [Theory]
    [InlineData(1, 20000, 10)]
    [InlineData(5, 2000, 10)]
    [InlineData(5, 20000, 1)]
    public async Task LocalBudgetStopsBeforeFurtherApiCalls(int calls, int tokens, int rpm)
    {
        await Select(Budget with { DailyCalls = calls, DailyTokens = tokens, Rpm = rpm });
        await Assert.ThrowsAsync<AiError>(() => Draft());
        Assert.Equal(3, server.Paths.Count);
    }

    [Fact]
    public async Task CancelsAndRejectsStaleConfirmation()
    {
        await Select();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => engine.DraftAsync(CopyDemo.Job,
            CopyDemo.Validate, new CancellationToken(true)));
        clock.Advance(TimeSpan.FromDays(1));
        await Assert.ThrowsAsync<AiError>(() => Draft());
        Assert.Equal(3, server.Paths.Count);
    }

    private async Task Select(Limits? limits = null)
    {
        server.Add(Catalog);
        server.Generate(new { ok = true });
        await engine.SelectAsync(Model, limits ?? Budget, true, default);
    }

    private Task<JsonElement> Draft() => engine.DraftAsync(CopyDemo.Job, CopyDemo.Validate, default);

    public void Dispose()
    {
        provider.Dispose();
        vault.Dispose();
        foreach (var file in folder.GetFiles()) file.Delete();
        folder.Delete();
    }

    private sealed class TestTime : TimeProvider
    {
        private readonly DateTimeOffset start = DateTimeOffset.UtcNow;
        private DateTimeOffset instant = new(2026, 12, 12, 12, 0, 0, TimeSpan.Zero);
        public override DateTimeOffset GetUtcNow() => instant + (DateTimeOffset.UtcNow - start);
        internal void Advance(TimeSpan offset) => instant += offset;
    }

    private sealed class Stub : HttpMessageHandler
    {
        internal string? ExpectedKey;
        internal readonly List<string> Paths = [];
        private readonly Queue<HttpResponseMessage> responses = [];
        internal void Add(object data, int status = 200) =>
            responses.Enqueue(new((HttpStatusCode)status) { Content = JsonContent.Create(data) });

        internal void Throttle(TimeSpan delay)
        {
            var response = new HttpResponseMessage(HttpStatusCode.TooManyRequests);
            response.Headers.RetryAfter = new(delay);
            responses.Enqueue(response);
        }

        internal static object Result(object value) => new
        {
            candidates = new[] { new { finishReason = "STOP",
                content = new { parts = new[] { new { text = JsonSerializer.Serialize(value) } } } } },
            usageMetadata = new { promptTokenCount = 10, candidatesTokenCount = 15, thoughtsTokenCount = 5, totalTokenCount = 30 }
        };

        internal void Generate(object value)
        {
            Add(new { totalTokens = 10 });
            Add(Result(value));
        }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Assert.True(request.Headers.GetValues("x-goog-api-key").Single() == ExpectedKey);
            var url = request.RequestUri!;
            Assert.True(url.AbsoluteUri.StartsWith("https://generativelanguage.googleapis.com/v1beta/", StringComparison.Ordinal)
                && !url.AbsoluteUri.Contains(ExpectedKey!) && !url.Query.Contains("key="));
            Paths.Add(url.PathAndQuery);
            if (url.AbsolutePath.EndsWith(":generateContent", StringComparison.Ordinal))
            {
                var obj = await request.Content!.ReadFromJsonAsync<JsonElement>(ct);
                var config = obj.GetProperty("generationConfig");
                Assert.Equal("application/json", config.GetProperty("responseMimeType").GetString());
                Assert.True(config.TryGetProperty("responseJsonSchema", out _));
            }
            return responses.Dequeue();
        }
    }
}
