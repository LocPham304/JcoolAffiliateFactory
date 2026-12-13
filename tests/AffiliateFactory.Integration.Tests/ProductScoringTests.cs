using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using AffiliateFactory.Application.Prompts;
using AffiliateFactory.Application.Services;
using AffiliateFactory.Core.Contracts;
using AffiliateFactory.Core.Entities;
using AffiliateFactory.Core.Enums;
using AffiliateFactory.Desktop;
using AffiliateFactory.Infrastructure;
using AffiliateFactory.Infrastructure.Configuration;
using AffiliateFactory.Infrastructure.Persistence;
using AffiliateFactory.Infrastructure.Providers;
using Dapper;
using Microsoft.Extensions.DependencyInjection;
using Xunit;
using Xunit.Abstractions;

namespace AffiliateFactory.Integration.Tests;

public sealed class ProductScoringTests(ITestOutputHelper output) : IDisposable
{
    private readonly DirectoryInfo temp = Directory.CreateTempSubdirectory("jcool-t08-");
    private StoragePaths Paths => StoragePaths.CreateForDirectory(temp.FullName);
    private static readonly DateTimeOffset Now = DateTimeOffset.UtcNow.AddMinutes(-1);
    private static readonly Product Product = new("qa", "qa-1", "Shopee", "https://shopee.vn/product/888/1",
        "Đèn học QA", "Công nghệ", "https://example.invalid/image.jpg", MetadataStatus.ManualVerified, null,
        Now, Now, "Đèn bàn", 200000, 250000, "QA", "LED", LastVerifiedUtc: Now);
    private static readonly AffiliateLink Link = new("qa-link", "qa", "QA", Product.SourceUrl,
        "https://example.invalid/affiliate", 10, null, AttributionStatus.ManualOnly, EligibilityStatus.Confirmed,
        Now, Now, VerificationStatus: AffiliateVerificationStatus.ProviderVerified, LastVerifiedUtc: Now);
    private static readonly DemandEvidence Demand = new(100, null, null, null, "QA", Now, true);
    private static readonly ScoreTarget Target = new("qa", false);

    [Fact]
    public void EvidenceRangeReproducibilityAndIndependentGate()
    {
        var profile = ScoringProfile.Default;
        var input = new ScoringInput(Target, Product, Link, Demand);
        var score = ProductScoringService.Calculate(input, profile, Now);
        Assert.Equal(100, score.Confirmed);
        Assert.Equal(100, score.Coverage);
        Assert.Equal(20000m, score.GrossVnd);
        Assert.Equal(Priority.High, score.Priority);
        Assert.Equal(JsonSerializer.Serialize(score), JsonSerializer.Serialize(ProductScoringService.Calculate(input, profile, Now)));
        var blocked = input with { Link = Link with { EligibilityStatus = EligibilityStatus.Blocked } };
        var high = ProductScoringService.Calculate(blocked, profile with { Weights = [0,40,30,15,10,5] }, Now);
        Assert.Equal(Priority.High, high.Priority);
        Assert.Equal(EligibilityStatus.Blocked, high.Eligibility);
        Assert.Null(high.GrossVnd);
        var partial = ProductScoringService.Calculate(blocked with { Demand = Demand with { Verified = false } }, profile, Now);
        Assert.Equal(45, partial.Coverage);
        Assert.Equal(45, partial.Confirmed);
        Assert.Equal(100, partial.Possible);
        Assert.Equal(Priority.Insufficient, partial.Priority);
        Assert.All(partial.Breakdown.Take(2), b => { Assert.Null(b.Points); Assert.NotNull(b.Evidence.Warning); });
        var manual = input with { Link = Link with { ProviderName = "Muasam.pro" }, Demand = null };
        Assert.Null(ProductScoringService.Calculate(manual, profile, Now).GrossVnd);
        Assert.Null(ProductScoringService.Calculate(input with { Link = Link with { VerificationStatus = AffiliateVerificationStatus.OperatorEntered } }, profile, Now).GrossVnd);
    }

    [Fact]
    public void UnknownStaleInvalidAndOutsideBandAreDistinct()
    {
        var profile = ScoringProfile.Default;
        Assert.Throws<InvalidDataException>(() => (profile with { Weights = [-1,56,15,15,10,5] }).Validate());
        Assert.Throws<InvalidDataException>(() => (profile with { Weights = [0,25,15,15,10,5] }).Validate());
        Assert.Throws<InvalidDataException>(() => (profile with { Bands = [new(100,1)] }).Validate());
        Assert.Throws<InvalidDataException>(() => (Demand with { Source = "" }).Validate(Now));
        var input = new ScoringInput(Target, Product, null, null);
        foreach (var p in new[] { Product with { CurrentPriceVnd = -1 }, Product with { CurrentPriceVnd = null },
            Product with { LastVerifiedUtc = Now.AddDays(-31) }, Product with { MetadataStatus = MetadataStatus.Unverified } })
            Assert.Null(ProductScoringService.Calculate(input with { Product = p }, profile, Now).Breakdown[2].Points);
        var outside = ProductScoringService.Calculate(input with { Product = Product with { CurrentPriceVnd = 700000 } }, profile, Now);
        Assert.Equal(0, outside.Breakdown[2].Points);
        Assert.Equal(30, outside.Confirmed);
        Assert.Equal(85, outside.Possible);
        Assert.NotEqual(outside.Fingerprint, ProductScoringService.Fingerprint(input with { Product = Product with { CurrentPriceVnd = 700000 } }, profile, Now.AddDays(31)));
        var empty = ProductScoringService.Calculate(input with { Product = Product with { Title = null, Category = null, CurrentPriceVnd = null } }, profile, Now);
        Assert.Equal(5, empty.Coverage);
        Assert.Equal(Priority.Insufficient, empty.Priority);
    }

    [Fact]
    public async Task ThousandCandidatesCancelAndPromotionPreserveHistory()
    {
        using var host = App.BuildHost(Paths);
        await host.Services.GetRequiredService<AppBootstrapService>().InitializeAsync();
        var hunter = host.Services.GetRequiredService<ProductHunterService>();
        var service = host.Services.GetRequiredService<ProductScoringService>();
        var store = host.Services.GetRequiredService<IScoringStore>();
        var csv = "ProductUrl,Marketplace,ProductTitle,Category,CurrentPriceVnd\n" +
            string.Join("\n", Enumerable.Range(1,1000).Select(i => $"https://shopee.vn/product/555/{i},Shopee,Đèn {i},Gia dụng,200000"));
        await hunter.CommitPreviewAsync(await hunter.PreviewDiscoveryAsync(CsvDiscoveryProvider.Id,
            new DiscoveryRequest(RawText: csv, SourceReference: "qa.csv")));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => service.RecalculateAsync(null, new CancellationToken(true)));
        Assert.Empty((await store.ReadAsync(default)).Scores);
        var sw = Stopwatch.StartNew();
        Assert.Equal(1000, await service.RecalculateAsync(null));
        var snapshot = await service.LoadAsync();
        output.WriteLine($"1000 rows, score + reload {sw.ElapsedMilliseconds} ms");
        Assert.True(sw.Elapsed < TimeSpan.FromSeconds(15));
        Assert.Equal(1000, snapshot.Scored);
        Assert.Equal(0, await service.RecalculateAsync(null));
        await hunter.PromoteCandidatesToCatalogAsync([snapshot.Rows[0].Input.Target.Id]);
        var next = await service.LoadAsync();
        Assert.Equal(1, next.Stale);
        var promoted = Assert.Single(next.Rows, r => !r.Input.Target.Hunter);
        Assert.True(promoted.Stale);
        Assert.Equal(1, await service.RecalculateAsync(new HashSet<ScoreTarget> { promoted.Input.Target }));
        Assert.Equal(2, (await store.HistoryAsync(promoted.Input.Target, default)).Scores.Length);
    }

    [Fact]
    public async Task MigrationAndProfileVersionsPreserveRecords()
    {
        using var host = App.BuildHost(Paths);
        var db = host.Services.GetRequiredService<IDatabaseInitializer>();
        await db.InitializeAsync();
        var repo = host.Services.GetRequiredService<IAppRepository>();
        await repo.UpsertProductAsync(Product);
        await using var sql = host.Services.GetRequiredService<SqliteConnectionFactory>().CreateConnection();
        await sql.ExecuteAsync("DROP TABLE ScoringHistory; DROP TABLE ScoringProfiles; DELETE FROM SchemaMigrations WHERE Version='005';");
        await db.InitializeAsync();
        await db.InitializeAsync();
        var store = host.Services.GetRequiredService<IScoringStore>();
        var service = host.Services.GetRequiredService<ProductScoringService>();
        Assert.Equal(1, await service.RecalculateAsync(null));
        await store.SaveDemandAsync(Target, Demand, default);
        Assert.Equal(1, (await service.LoadAsync()).Stale);
        await service.RecalculateAsync(null);
        await store.SaveProfileAsync(ScoringProfile.Default with { Version = 2 }, default);
        Assert.Equal(1, (await service.LoadAsync()).Stale);
        await service.RecalculateAsync(null);
        Assert.Equal(3, (await store.HistoryAsync(Target, default)).Scores.Length);
        Assert.Equal(Product.Title, (await repo.GetProductByIdAsync(Product.Id))!.Title);
        await repo.DeleteProductAsync(Product.Id);
        Assert.Empty((await store.ReadAsync(default)).Scores);
    }

    [Fact]
    public async Task SharedQuotaCacheRevalidationAndPersistence()
    {
        var fake = new FakeAi();
        using var services = new ServiceCollection().AddAffiliateFactoryInfrastructure(Paths)
            .AddSingleton<IAIProvider>(fake).BuildServiceProvider();
        await services.GetRequiredService<IDatabaseInitializer>().InitializeAsync();
        var repo = services.GetRequiredService<IAppRepository>();
        await repo.UpsertProductAsync(Product);
        await repo.UpsertAffiliateLinkAsync(Link);
        var state = services.GetRequiredService<IAiStateStore>();
        var model = AccountManagerService.DefaultPreferredGeminiModel;
        services.GetRequiredService<ICredentialStore>().WriteSecret(IntegrationStatusService.GeminiApiKeyName, Guid.NewGuid().ToString());
        await repo.SetSettingAsync(AccountSettingKeys.GeminiFreeTierConfirmed, "true", Now);
        await repo.SetSettingAsync(AccountSettingKeys.GeminiDiscoveredModels, JsonSerializer.Serialize(new[]{model}), Now);
        var scores = services.GetRequiredService<ProductScoringService>();
        var ai = services.GetRequiredService<ProductEvaluationService>();
        var content = services.GetRequiredService<AIContentService>();
        await scores.RecalculateAsync(null);
        var row = (await scores.LoadAsync()).Rows.Single();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => ai.EvaluateAsync(row, new CancellationToken(true)));
        var ledger = state.ReadState();
        ledger.Today(DateTimeOffset.UtcNow).Generations = 20;
        state.SaveState(ledger);
        await Assert.ThrowsAsync<AiError>(() => ai.EvaluateAsync(row));
        Assert.Equal(0, fake.Calls);
        ledger.Usage.Generations = 0;
        state.SaveState(ledger);
        fake.Mode = "broken";
        await Assert.ThrowsAsync<AiError>(() => ai.EvaluateAsync(row));
        fake.Mode = "claim";
        await Assert.ThrowsAsync<AiError>(() => ai.EvaluateAsync(row));
        Assert.Empty(state.ReadState().CacheEntries);
        fake.Mode = "ok";
        Assert.False((await ai.EvaluateAsync(row)).FromCache);
        ledger = state.ReadState();
        ledger.Usage.Total = 50000;
        state.SaveState(ledger);
        Assert.True((await ai.EvaluateAsync(row)).FromCache);
        await Assert.ThrowsAsync<AiError>(() => content.GenerateAsync(new ContentGenerationRequest(Product.Id,
            SocialChannel.Threads, ContentType.ThreadsPost, ContentStyle.GenZNatural, ContentLength.Short, 1)));
        Assert.Equal(3, fake.Calls);
        await repo.UpsertProductAsync(Product with { Title = "Đèn bàn mới" });
        await Assert.ThrowsAsync<InvalidDataException>(() => ai.EvaluateAsync(row));
        await scores.RecalculateAsync(null);
        var changed = (await scores.LoadAsync()).Rows.Single();
        await Assert.ThrowsAsync<AiError>(() => ai.EvaluateAsync(changed));
        ledger = state.ReadState();
        ledger.Usage.Total = 0;
        state.SaveState(ledger);
        Assert.False((await ai.EvaluateAsync(changed)).FromCache);
        using var restart = App.BuildHost(Paths);
        var snapshot = await restart.Services.GetRequiredService<ProductScoringService>().LoadAsync();
        Assert.Equal(3, snapshot.AiRuns);
        Assert.Equal(1, snapshot.Hits);
        Assert.Equal(changed.Fingerprint, snapshot.Rows[0].Evaluation!.Fingerprint);
    }

    [Fact]
    public async Task Http429StopsFurtherEvaluationsAndD06BeforeNetwork()
    {
        var handler = new QuotaHandler();
        using var sp = new ServiceCollection().AddAffiliateFactoryInfrastructure(Paths)
            .AddSingleton<IAIProvider>(s => new GeminiProvider(s.GetRequiredService<ICredentialStore>(),
                s.GetRequiredService<IAiStateStore>(), TimeProvider.System, handler)).BuildServiceProvider();
        await sp.GetRequiredService<IDatabaseInitializer>().InitializeAsync();
        var repo = sp.GetRequiredService<IAppRepository>();
        await repo.UpsertProductAsync(Product);
        sp.GetRequiredService<ICredentialStore>().WriteSecret(IntegrationStatusService.GeminiApiKeyName, Guid.NewGuid().ToString());
        await repo.SetSettingAsync(AccountSettingKeys.GeminiFreeTierConfirmed, "true", Now);
        await repo.SetSettingAsync(AccountSettingKeys.GeminiDiscoveredModels,
            JsonSerializer.Serialize(new[] { AccountManagerService.DefaultPreferredGeminiModel }), Now);
        var scoring = sp.GetRequiredService<ProductScoringService>();
        var ai = sp.GetRequiredService<ProductEvaluationService>();
        var studio = sp.GetRequiredService<AIContentService>();
        await scoring.RecalculateAsync(null);
        var row = (await scoring.LoadAsync()).Rows.Single();
        await Assert.ThrowsAsync<AiError>(() => ai.EvaluateAsync(row));
        Assert.True((await studio.GetUsageSummaryAsync()).IsExhausted);
        await Assert.ThrowsAsync<AiError>(() => ai.EvaluateAsync(row));
        await Assert.ThrowsAsync<AiError>(() => studio.GenerateAsync(new ContentGenerationRequest(Product.Id,
            SocialChannel.Threads, ContentType.ThreadsPost, ContentStyle.GenZNatural, ContentLength.Short, 1)));
        Assert.Equal(2, handler.Requests);
        Assert.Equal(0, (await scoring.LoadAsync()).AiRuns);
    }

    private sealed class QuotaHandler : HttpMessageHandler
    {
        public int Requests;
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Requests++;
            return Task.FromResult(request.RequestUri!.AbsolutePath.EndsWith(":countTokens", StringComparison.Ordinal)
                ? new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("""{"totalTokens":120}""") }
                : new HttpResponseMessage(HttpStatusCode.TooManyRequests) { Content = new StringContent("{}") });
        }
    }

    private sealed class FakeAi : IAIProvider
    {
        public string Name => "Gemini";
        public string Mode = "";
        public int Calls;
        public Task<IReadOnlyList<string>> ListModelsAsync(CancellationToken ct) => throw new NotSupportedException();
        public Task<JsonElement> GenerateJsonAsync(string model, JsonTask task, AiLimits limits, CancellationToken ct)
        {
            Calls++;
            Assert.DoesNotContain("https:", task.Prompt);
            if (Mode == "broken") return Task.FromResult(JsonSerializer.SerializeToElement(new { }));
            var data = new Dictionary<string,object>();
            foreach (var field in task.Schema.GetProperty("properties").EnumerateObject())
            {
                var value = field.Value;
                data[field.Name] = value.TryGetProperty("items", out var items) ?
                    new[] { items.GetProperty("enum")[0].GetString() } : value.GetProperty("enum")[0].GetString()!;
            }
            if (Mode == "claim") data["Summary"] = "Đã bán 999 đơn, đảm bảo thu nhập.";
            return Task.FromResult(JsonSerializer.SerializeToElement(data));
        }
    }
    public void Dispose()
    {
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        temp.Delete(true);
    }
}
