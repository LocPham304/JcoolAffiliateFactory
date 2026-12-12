using System.Text.Json;
using AffiliateFactory.Application.Services;
using AffiliateFactory.Core.Contracts;
using AffiliateFactory.Core.Enums;
using AffiliateFactory.Worker;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace AffiliateFactory.Application.Tests;

public sealed class ApplicationAndWorkerTests
{
    [Fact]
    public async Task AiEngineEnforcesLimitsCachesResultsAndVerifiesProbe()
    {
        var store = new InMemoryAiStateStore();
        var provider = new FakeAiProvider();
        var engine = new AiEngine(provider, store, TimeProvider.System);

        var models = await engine.TestConnectionAsync(default);
        Assert.Contains("gemini-3.5-flash-lite", models);

        await Assert.ThrowsAsync<AiError>(() => engine.SelectAsync(
            "gemini-3.5-flash-lite", new AiLimits(15, 250_000, 500, 21, 50_000), true, default));
        await Assert.ThrowsAsync<AiError>(() => engine.SelectAsync(
            "gemini-3.5-flash-lite", new AiLimits(15, 250_000, 500, 20, 50_000), false, default));

        await engine.SelectAsync(
            "gemini-3.5-flash-lite", new AiLimits(15, 250_000, 500, 20, 50_000), true, default);
        Assert.Equal(1, provider.GenerateCalls);

        var schema = JsonSerializer.SerializeToElement(new { type = "object" });
        var task = new JsonTask("Draft prompt", schema, 512);
        var first = await engine.DraftAsync(task, _ => { }, default);
        var second = await engine.DraftAsync(task, _ => { }, default);
        Assert.Equal(first.GetRawText(), second.GetRawText());
        Assert.Equal(2, provider.GenerateCalls); // 1 probe + 1 draft; second draft came from cache
        Assert.Equal(1, store.ReadState().Usage.Hits);
    }

    [Fact]
    public async Task WorkerSupportsCancellationErrorIsolationAndRedaction()
    {
        var redactor = new FakeRedactor();
        using var worker = new BackgroundExecutionService(
            NullLogger<BackgroundExecutionService>.Instance, redactor, TimeProvider.System);

        await worker.StartAsync(default);
        Assert.Equal(WorkerJobState.Idle, worker.GetStatus().State);

        // Graceful cancellation
        using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(50));
        await worker.RunJobAsync("LongJob", async ct => await Task.Delay(TimeSpan.FromSeconds(10), ct), cts.Token);
        Assert.Equal(WorkerJobState.Stopped, worker.GetStatus().State);

        // Error isolation + secret redaction
        await worker.RunJobAsync("FaultyJob", _ => throw new InvalidOperationException("Failed with AIzaSECRETKEY123456789012345"), default);
        var faulted = worker.GetStatus();
        Assert.Equal(WorkerJobState.Faulted, faulted.State);
        Assert.DoesNotContain("AIzaSECRETKEY", faulted.LastErrorMessage);
        Assert.Contains("[REDACTED]", faulted.LastErrorMessage);

        // Successful job after fault
        var corr = await worker.RunJobAsync("HealthyJob", _ => Task.CompletedTask, default);
        Assert.False(string.IsNullOrWhiteSpace(corr));
        var idle = worker.GetStatus();
        Assert.Equal(WorkerJobState.Idle, idle.State);
        Assert.Equal(1, idle.CompletedJobsCount);

        await worker.StopAsync(default);
        Assert.Equal(WorkerJobState.Stopped, worker.GetStatus().State);
    }

    private sealed class InMemoryAiStateStore : IAiStateStore
    {
        private AiProviderState state = new();
        public AiProviderState ReadState() => state;
        public void SaveState(AiProviderState next) => state = next;
    }

    private sealed class FakeAiProvider : IAIProvider
    {
        public string Name => "Gemini";
        public int GenerateCalls { get; private set; }

        public Task<IReadOnlyList<string>> ListModelsAsync(CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<string>>(["gemini-3.5-flash-lite", "gemini-3.8-flash"]);

        public Task<JsonElement> GenerateJsonAsync(string model, JsonTask task, AiLimits limits, CancellationToken ct)
        {
            GenerateCalls++;
            return Task.FromResult(JsonSerializer.SerializeToElement(new { ok = true }));
        }
    }

    private sealed class FakeRedactor : ISensitiveDataRedactor
    {
        public string Redact(string? input) =>
            string.IsNullOrEmpty(input) ? "" : input.Replace("AIzaSECRETKEY123456789012345", "[REDACTED]");
    }
}
