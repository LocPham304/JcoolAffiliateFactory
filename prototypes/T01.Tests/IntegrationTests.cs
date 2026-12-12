using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Web;
using T00;
using Xunit;

namespace T01.Tests;

public sealed class IntegrationTests : IDisposable
{
    private readonly DirectoryInfo dir = Directory.CreateTempSubdirectory("jcool-t01-");
    private readonly SocialStore store;
    private readonly FakeGraph graph = new();
    private readonly string token = Convert.ToHexString(RandomNumberGenerator.GetBytes(24));

    public IntegrationTests() => store = new SocialStore(dir.FullName);

    [Fact]
    public void GalleryRequiresSameProductAndRightsOrUsesBoundIllustrations()
    {
        var media = new ProductMedia(dir.FullName);
        var key = ProductMedia.Key(Fashion.Jeans.Url);
        Assert.Equal(key, ProductMedia.Key("https://shopee.vn/product/1564590253/27989187101?x=ignored"));
        var pictures = media.Resolve(Fashion.Jeans.Url, default);
        Assert.True(pictures.IsIllustration);
        Assert.Equal(3, pictures.Files.Length);
        var source = Path.Combine(dir.FullName, "sources", key);
        Directory.CreateDirectory(source);
        File.Copy(pictures.Files[0], Path.Combine(source, "example.png"));
        void Save(string url, bool allowed) => File.WriteAllText(Path.Combine(source, "source.json"),
            JsonSerializer.Serialize(new { ProductUrl = url, ApprovedForUse = allowed, Images = new[] { "example.png" } }));
        Save(Catalog.Products[0].Url, true);
        Assert.Throws<InvalidDataException>(() => media.Resolve(Fashion.Jeans.Url, default));
        Save(Fashion.Jeans.Url, false);
        Assert.Throws<InvalidDataException>(() => media.Resolve(Fashion.Jeans.Url, default));
        Save(Fashion.Jeans.Url, true);
        var verified = media.Resolve(Fashion.Jeans.Url, default);
        Assert.False(verified.IsIllustration);
        Assert.Single(verified.Files);
        var draft = store.Stage("Sample", pictures);
        store.Review("APPROVE " + draft.Digest);
        Assert.Equal("PENDING", store.Stage("Sample", verified).Decision);
        Assert.Throws<InvalidDataException>(() => media.Resolve("https://shopee.vn/product/1/2", default));
        Assert.Throws<InvalidDataException>(() => media.Resolve("https://s.shopee.vn/abc", default));
    }

    [Fact]
    public void ManualInputKeepsUnknownFieldsAndRejectsUntrustedData()
    {
        var provider = new ManualAffiliate();
        Assert.Equal(3, Catalog.Import(provider).Length);
        var partial = provider.Import(new(Fashion.Jeans.Url));
        Assert.Null(partial.Title);
        Assert.Null(partial.EstimateVnd);
        Assert.Null(partial.Image);
        Assert.Null(partial.Converted);
        Assert.Null(partial.Percentage);
        var completed = partial with { Image = "https://example.invalid/photo",
            Converted = "https://example.invalid/link", Percentage = 2.5m, EstimateVnd = 1000 };
        Assert.Equal(completed, provider.Import(completed));
        Assert.Throws<InvalidDataException>(() => provider.Import(partial with { Url = "https://shopee.vn.evil.test/product/1/2" }));
        Assert.Throws<InvalidDataException>(() => provider.Import(partial with { Url = "https://shopee.vn/search?q=abc" }));
        Assert.Throws<InvalidDataException>(() => provider.Import(partial with { Percentage = 120 }));
        Assert.Throws<InvalidDataException>(() => provider.Import(partial with { EstimateVnd = -1 }));
        Assert.Throws<InvalidDataException>(() => provider.Import(partial with { Converted = partial.Url }));
        Assert.Throws<InvalidDataException>(() => provider.Import(partial with { Image = "file:///private" }));
        Assert.Throws<InvalidDataException>(() => provider.Import(new("https://shop.tiktok.com/invalid/path")));
        Assert.Throws<InvalidDataException>(() => Fashion.Request(partial));
        var missingTitle = Catalog.Import(provider);
        missingTitle[0] = missingTitle[0] with { Title = null };
        Assert.Throws<InvalidDataException>(() => Drafts.Request(missingTitle, new Examples()));
    }

    [Fact]
    public void RejectsUnverifiedClaimsAndKeepsTrackingDataLocal()
    {
        var listings = Catalog.Import(new ManualAffiliate());
        listings[0] = listings[0] with { Converted = "https://example.invalid/ref", EstimateVnd = 12345 };
        var job = Drafts.Request(listings, new Examples());
        Assert.DoesNotContain("example.invalid", job.Prompt);
        Assert.DoesNotContain("12345", job.Prompt);
        var job2 = Fashion.Request(Fashion.Jeans);
        var data = job2.Schema.GetProperty("properties").EnumerateObject()
            .ToDictionary(x => x.Name, x => x.Value.GetProperty("enum")[0].GetString());
        var draft = Fashion.Validate(JsonSerializer.SerializeToElement(data));
        Assert.Contains("hoa hồng", draft.WithDisclosure(draft.Threads));
        foreach (var claim in new[] { "chính hãng", "mình đã mua", "giảm 50%", "có sẵn", "trị bệnh", "vải 100% cotton" })
        {
            data["outfit"] = claim;
            Assert.Throws<InvalidDataException>(() => Fashion.Validate(JsonSerializer.SerializeToElement(data)));
        }

        static Dictionary<string, object> Row(int match, string hook, string question) => new()
        {
            ["intent"] = "shopping", ["match"] = match,
            ["threads"] = "Một gợi ý cho bạn là [SP].",
            ["facebook"] = "Trước khi quyết định, bạn có thể tham khảo [SP].",
            ["intro"] = "Sản phẩm được giới thiệu là [SP].",
            ["disclosure"] = Drafts.Disclosure,
            ["reply"] = "Bạn thử xem [SP] nhé.",
            ["hook"] = hook, ["question"] = question
        };
        var payload = new Dictionary<string, object>
        {
            ["one"] = Row(1, "Đang sắp xếp lại tủ đồ?", "Bạn định treo loại quần áo nào?"),
            ["two"] = Row(2, "Bạn thích dùng chuột không dây?", "Bạn dùng máy tính ở nhà hay mang theo đi làm?"),
            ["three"] = Row(3, "Đang tìm bình nước 500 ml?", "Bạn muốn mang bình đi làm hay đi học?"),
            ["ignore"] = "other"
        };
        var drafts = Drafts.Validate(JsonSerializer.SerializeToElement(payload));
        Assert.Equal(3, drafts.Length);
        Assert.Contains("móc treo quần áo Inochi", drafts[0].Threads);
        Assert.Contains("chuột không dây Logitech M331", drafts[1].Facebook);
        Assert.Contains("bình nước Tune 500 ml bằng thép không gỉ", drafts[2].Reply);
        Assert.All(drafts, d => Assert.Equal(Drafts.Disclosure, d.Disclosure));

        payload["ignore"] = "shopping";
        Assert.Throws<AiError>(() => Drafts.Validate(JsonSerializer.SerializeToElement(payload)));
        payload["ignore"] = "other";
        ((Dictionary<string, object>)payload["one"])["hook"] = "Đang tìm bình nước 500 ml?";
        Assert.Throws<AiError>(() => Drafts.Validate(JsonSerializer.SerializeToElement(payload)));
        ((Dictionary<string, object>)payload["one"])["hook"] = "Đang sắp xếp lại tủ đồ?";
        ((Dictionary<string, object>)payload["one"])["threads"] = "Hàng chính hãng giảm 50% có sẵn";
        Assert.Throws<AiError>(() => Drafts.Validate(JsonSerializer.SerializeToElement(payload)));
    }

    [Fact]
    public async Task ThreadsOAuthRequiresCorrectCallbackAndStoresVerifiedTokenOnly()
    {
        var login = new ThreadsLogin("123", new Uri("https://example.invalid/callback"));
        var state = HttpUtility.ParseQueryString(new Uri(login.AuthorizationUrl).Query)["state"];
        var cb = $"https://example.invalid/callback?code=fixture&state={state}";
        using var api = new ThreadsClient(store, graph);
        await Assert.ThrowsAsync<MetaException>(() => api.ConnectAsync(login, cb + "bad", token, default));
        await Assert.ThrowsAsync<MetaException>(() => api.ConnectAsync(login, cb.Replace("callback", "other"), token, default));
        Assert.Empty(graph.Requests);
        graph.Add(new { access_token = token, user_id = 111 });
        graph.Add(new { id = "111", username = "test" });
        var target = await api.ConnectAsync(login, cb, token, default);
        Assert.Equal("111", target.Id);
        Assert.Equal("/oauth/access_token", graph.Requests[0].Path);
        Assert.Throws<MetaException>(() => login.ExchangeForm(cb, token));
        store.Dispose();
        Assert.DoesNotContain(token, Encoding.UTF8.GetString(File.ReadAllBytes(Path.Combine(dir.FullName, "state.dpapi"))));
        using var copy = new SocialStore(dir.FullName);
        Assert.True(copy.Read(Network.Threads)?.Token == token);
        copy.Write(Network.Threads, null);
        Assert.Null(copy.Read(Network.Threads));
    }

    [Fact]
    public async Task RejectedTokenAndExpiredSessions()
    {
        using var api = new ThreadsClient(store, graph);
        var login = new ThreadsLogin("123", new Uri("https://example.invalid/login"));
        var state = HttpUtility.ParseQueryString(new Uri(login.AuthorizationUrl).Query)["state"];
        graph.Add(new { error = new { code = 190, message = token } }, 400);
        var error = await Assert.ThrowsAsync<MetaException>(() => api.ConnectAsync(login,
            $"https://example.invalid/login?code=test&state={state}", token, default));
        Assert.Equal(MetaIssue.Expired, error.Issue);
        Assert.DoesNotContain(token, error.ToString());
        Assert.Null(store.Read(Network.Threads));
        store.Write(Network.Threads, new Grant { Token = token, Expires = DateTimeOffset.UtcNow.AddMinutes(-2) });
        Assert.Equal(MetaIssue.Expired, (await Assert.ThrowsAsync<MetaException>(() => api.AccountAsync(default))).Issue);
        Assert.Single(graph.Requests);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task SimulatedThreadsPublishReturnsPostNotContainerAndRejectsDuplicates(bool link)
    {
        store.Write(Network.Threads, new Grant { Token = token, Expires = DateTimeOffset.UtcNow.AddMinutes(5) });
        using var api = new ThreadsClient(store, graph, new ShortDelay());
        var identity = new { id = "111", username = "test" };
        graph.Add(identity);
        graph.Add(identity);
        graph.Add(new { data = new[] { new { quota_usage = 0, config = new { quota_total = 1 } } } });
        graph.Add(new { id = "222" });
        graph.Add(new { status = "FINISHED" });
        graph.Add(new { id = "333" });
        var post = new Post("Demo", link ? new Uri("https://example.invalid/test") : null);
        var flow = new Publication(store);
        var id = await flow.SendAsync(api, post, (_, _, _) => true, default);
        Assert.Equal("333", id);
        Assert.Equal(link, graph.Requests[3].Content.Contains("link_attachment="));
        Assert.Equal("creation_id=222", graph.Requests[5].Content);
        Assert.Equal("333", store.State.Attempts.Single().Value.PostId);
        graph.Add(identity);
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            flow.SendAsync(api, post with { Text = "  Demo " }, (_, _, _) => true, default));
        Assert.Equal(2, graph.Requests.Count(x => x.Method == HttpMethod.Post));
    }

    [Fact]
    public async Task SimulatedPageDiscoveryValidatesTargetAndUsesPageToken()
    {
        using var api = new FacebookClient(store, graph);
        graph.Add(new { data = Array.Empty<object>(), paging = new { next = "https://example.invalid/never",
            cursors = new { after = "abc" } } });
        graph.Add(new { data = new[] { new { id = "456", access_token = token, tasks = new[] { "CREATE_CONTENT" } } } });
        var page = new { id = "456", name = "Page" };
        graph.Add(page);
        await api.SelectPageAsync("operator", "456", DateTimeOffset.UtcNow.AddMinutes(5), default);
        graph.Add(page);
        graph.Add(page);
        graph.Add(new { id = "456_12" });
        var post = new Post("Trial", new Uri("https://example.invalid/test"));
        Assert.Equal("456_12", await new Publication(store).SendAsync(api, post, (_, _, _) => true, default));
        Assert.True(graph.LastBearer == token);
        Assert.Equal("/v27.0/456/feed", graph.Requests.Last().Path);
        Assert.Contains("link=", graph.Requests.Last().Content);
    }

    [Fact]
    public async Task DryApprovalCannotSendAndFailedDispatchStaysBlockedAfterRestart()
    {
        var preview = store.Stage("Trial");
        var approved = store.Review("APPROVE " + preview.Digest);
        Assert.Equal("APPROVED-DRY-ONLY", approved.Decision);
        Assert.Equal("PENDING", store.Stage("New draft").Decision);
        Assert.Throws<InvalidDataException>(() => store.Review("APPROVE " + preview.Digest));
        store.Write(Network.Facebook, new Grant { Token = token, Expires = DateTimeOffset.UtcNow.AddMinutes(5) });
        using var api = new FacebookClient(store, graph);
        var flow = new Publication(store);
        var post = new Post("Trial");
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            flow.SendAsync(api, post, (_, _, _) => true, new CancellationToken(true)));
        Assert.Empty(graph.Requests);
        var page = new { id = "20", name = "test" };
        graph.Add(page);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => flow.SendAsync(api, post, (_, _, _) => false, default));
        Assert.Empty(store.State.Attempts);
        graph.Add(page);
        graph.Add(page);
        graph.Add(new { error = new { code = 4 } }, 429);
        await Assert.ThrowsAsync<MetaException>(() => flow.SendAsync(api, post, (_, _, _) => true, default));
        store.Dispose();
        using var reopened = new SocialStore(dir.FullName);
        Assert.Equal("NEEDS-RECONCILIATION", reopened.State.Attempts.Single().Value.Status);
        Assert.Null(reopened.State.Attempts.Single().Value.PostId);
        using var next = new FacebookClient(reopened, graph);
        graph.Add(page);
        await Assert.ThrowsAsync<InvalidOperationException>(() => new Publication(reopened).SendAsync(next,
            post, (_, _, _) => true, default));
        Assert.Single(graph.Requests, x => x.Method == HttpMethod.Post);
    }

    [Fact]
    public async Task FacebookPageDiscoveryRejectsExpiredMissingTaskAndUnknownPage()
    {
        using var api = new FacebookClient(store, graph);
        var expired = await Assert.ThrowsAsync<MetaException>(() =>
            api.SelectPageAsync("operator", "456", DateTimeOffset.UtcNow.AddMinutes(-1), default));
        Assert.Equal(MetaIssue.Expired, expired.Issue);
        Assert.Empty(graph.Requests);

        graph.Add(new { data = new[] { new { id = "456", access_token = token, tasks = new[] { "ANALYZE" } } } });
        var denied = await Assert.ThrowsAsync<MetaException>(() =>
            api.SelectPageAsync("operator", "456", DateTimeOffset.UtcNow.AddMinutes(5), default));
        Assert.Equal(MetaIssue.Denied, denied.Issue);
        Assert.Null(store.Read(Network.Facebook));

        graph.Add(new { data = new[] { new { id = "999", access_token = token, tasks = new[] { "CREATE_CONTENT" } } } });
        var missing = await Assert.ThrowsAsync<MetaException>(() =>
            api.SelectPageAsync("operator", "456", DateTimeOffset.UtcNow.AddMinutes(5), default));
        Assert.Equal(MetaIssue.NoPage, missing.Issue);
        Assert.Null(store.Read(Network.Facebook));
    }

    [Fact]
    public async Task ThreadsPublishStopsOnQuotaLimitOrUnfinishedContainer()
    {
        store.Write(Network.Threads, new Grant { Token = token, Expires = DateTimeOffset.UtcNow.AddMinutes(5) });
        using var api = new ThreadsClient(store, graph, new ShortDelay());
        var flow = new Publication(store);
        var identity = new { id = "111", username = "test" };

        graph.Add(identity);
        graph.Add(identity);
        graph.Add(new { data = new[] { new { quota_usage = 250, config = new { quota_total = 250 } } } });
        var limited = await Assert.ThrowsAsync<MetaException>(() =>
            flow.SendAsync(api, new Post("Quota test"), (_, _, _) => true, default));
        Assert.Equal(MetaIssue.RateLimited, limited.Issue);
        Assert.DoesNotContain(graph.Requests, x => x.Method == HttpMethod.Post);

        graph.Add(identity);
        graph.Add(identity);
        graph.Add(new { data = new[] { new { quota_usage = 0, config = new { quota_total = 250 } } } });
        graph.Add(new { id = "222" });
        graph.Add(new { status = "IN_PROGRESS" });
        var notReady = await Assert.ThrowsAsync<MetaException>(() =>
            flow.SendAsync(api, new Post("Container test"), (_, _, _) => true, default));
        Assert.Equal(MetaIssue.NotReady, notReady.Issue);
        Assert.Single(graph.Requests, x => x.Method == HttpMethod.Post && x.Path == "/v1.0/me/threads");
        Assert.DoesNotContain(graph.Requests, x => x.Path == "/v1.0/me/threads_publish");
    }

    [Fact]
    public async Task AiLimitsQuotaExhaustionAndRejectedKeyAreEnforcedWithoutLeakingSecrets()
    {
        var aiDir = Directory.CreateTempSubdirectory("jcool-t01-ai-");
        try
        {
            using var vault = new Vault(aiDir.FullName);
            var job = Fashion.Request(Fashion.Jeans);
            var today = vault.State.Today(DateTimeOffset.UtcNow).Date;
            vault.State.ApiKey = token;
            vault.State.Model = new("gemini-3.5-flash-lite", new(15, 250000, 500, 21, 50000), today);
            await Assert.ThrowsAsync<AiError>(() => Drafts.GenerateAsync(vault, job, Fashion.Validate, default));

            vault.State.Model = new("gemini-3.5-flash-lite", new(15, 250000, 500, 20, 50000), today);
            vault.State.Today(DateTimeOffset.UtcNow).Exhausted = true;
            vault.Save();
            var geminiCalls = 0;
            using var provider = new GeminiProvider(vault, TimeProvider.System, new FakeGemini(_ =>
            {
                geminiCalls++;
                return new(HttpStatusCode.OK);
            }));
            var engine = new AiEngine(provider, vault, TimeProvider.System);
            await Assert.ThrowsAsync<AiError>(() => engine.DraftAsync(job, _ => { }, default));
            Assert.Equal(0, geminiCalls);

            vault.State.Today(DateTimeOffset.UtcNow).Exhausted = false;
            vault.Save();
            using var rejectedProvider = new GeminiProvider(vault, TimeProvider.System, new FakeGemini(_ =>
                new(HttpStatusCode.BadRequest)
                {
                    Content = JsonContent.Create(new
                    {
                        error = new { message = "bad key " + token, details = new[] { new { reason = "API_KEY_REVOKED" } } }
                    })
                }));
            var rejected = await Assert.ThrowsAsync<AiError>(() => rejectedProvider.ListModelsAsync(default));
            Assert.Contains("rejected the API key", rejected.Message);
            Assert.DoesNotContain(token, rejected.ToString());
        }
        finally { aiDir.Delete(recursive: true); }
    }

    public void Dispose()
    {
        store.Dispose();
        if (dir.FullName.StartsWith(Path.Combine(Path.GetFullPath(Path.GetTempPath()), "jcool-t01-"),
            StringComparison.OrdinalIgnoreCase)) dir.Delete(recursive: true);
    }

    private sealed class ShortDelay : TimeProvider
    {
        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period) =>
            System.CreateTimer(callback, state, TimeSpan.FromMilliseconds(1), period);
    }

    private sealed class FakeGraph : HttpMessageHandler
    {
        public readonly List<(HttpMethod Method, string Path, string Content)> Requests = [];
        public string? LastBearer;
        private readonly Queue<HttpResponseMessage> replies = new();
        public void Add(object value, int status = 200) =>
            replies.Enqueue(new((HttpStatusCode)status) { Content = JsonContent.Create(value) });

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            var url = request.RequestUri!;
            Assert.True(url.Host is "graph.threads.com" or "graph.facebook.com");
            Assert.DoesNotContain("access_token=", url.Query);
            LastBearer = request.Headers.Authorization?.Parameter;
            Requests.Add((request.Method, url.AbsolutePath,
                request.Content == null ? "" : await request.Content.ReadAsStringAsync(ct)));
            return replies.Dequeue();
        }
    }

    private sealed class FakeGemini(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) =>
            Task.FromResult(respond(request));
    }
}
