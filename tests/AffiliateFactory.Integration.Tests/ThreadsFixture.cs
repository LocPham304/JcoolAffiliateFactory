using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Web;
using AffiliateFactory.Application.Services;
using AffiliateFactory.Core.Entities;
using AffiliateFactory.Core.Enums;
using AffiliateFactory.Core.Validation;

namespace AffiliateFactory.Integration.Tests;

internal sealed class ThreadsFixture : HttpMessageHandler
{
    public int QuotaStatus = 200;
    public int PublishStatus = 200;
    public int Posts { get; private set; }
    public int Requests { get; private set; }
    public string? Text { get; private set; }
    public string? AiLabel { get; private set; }
    public bool VerifyFails { get; set; }
    public string Marker { get; } = Guid.NewGuid().ToString("N");
    public string User = "777";
    public Action? OnCreate { get; set; }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        Requests++;
        var uri = request.RequestUri!;
        if (uri.Host != "graph.threads.com" || uri.Query.Contains(Marker)) throw new InvalidOperationException();
        var form = HttpUtility.ParseQueryString(request.Content == null ? "" : await request.Content.ReadAsStringAsync(ct));
        if (uri.AbsolutePath != "/oauth/access_token" && request.Headers.Authorization?.Scheme != "Bearer")
            throw new InvalidOperationException();
        static HttpResponseMessage Json(object data, int status = 200) =>
            new((HttpStatusCode)status) { Content = JsonContent.Create(data) };
        var post = new { id = "999", text = Text, permalink = "https://www.threads.com/@qa_mock_only/post/EXAMPLE",
            timestamp = DateTimeOffset.UtcNow.AddSeconds(2) };
        switch (uri.AbsolutePath)
        {
            case "/oauth/access_token" when request.Method == HttpMethod.Post && form["grant_type"] == "authorization_code":
                return Json(new { access_token = Marker, user_id = 777 });
            case "/refresh_access_token" when uri.Query == "?grant_type=th_refresh_token":
                return Json(new { access_token = Marker, expires_in = 5184000 });
            case "/v1.0/me": return Json(new { id = User, username = "qa_mock_only" });
            case "/v1.0/777/threads_publishing_limit":
                return Json(new { data = new[] { new { quota_usage = 2, config = new { quota_total = 250 } } } }, QuotaStatus);
            case "/v1.0/777/threads" when request.Method == HttpMethod.Get: return Json(new { data = new[] { post } });
            case "/v1.0/777/threads" when form["media_type"] == "TEXT":
                Text = form["text"];
                AiLabel = form["is_made_with_ai"];
                OnCreate?.Invoke();
                return Json(new { id = "888" });
            case "/v1.0/888": return Json(new { status = Posts == 0 ? "FINISHED" : "PUBLISHED" });
            case "/v1.0/777/threads_publish" when request.Method == HttpMethod.Post && form["creation_id"] == "888":
                Posts++;
                if (PublishStatus == 0) throw new TaskCanceledException(Marker);
                if (PublishStatus == 400) return Json(new { error = new { code = 100, message = Marker } }, 400);
                return Json(new { id = "999" }, PublishStatus);
            case "/v1.0/999": return Json(post, VerifyFails ? 503 : 200);
            default: throw new InvalidOperationException();
        }
    }

    public static ThreadsSource Example()
    {
        var now = DateTimeOffset.UtcNow;
        var product = new Product("test-product", "fixture", "Shopee", "https://example.invalid/p", "Quần jean ống suông",
            "Thời trang", null, MetadataStatus.ManualVerified, null, now, now);
        var link = new AffiliateLink("test-link", product.Id, "Fixture", product.SourceUrl, "https://example.invalid/item?a=1&b=2",
            null, null, AttributionStatus.ManualOnly, EligibilityStatus.Confirmed, now, now,
            VerificationStatus: AffiliateVerificationStatus.ProviderVerified);
        const string text = "Jean trắng đi cùng áo vàng bơ hay sơ mi sọc xanh? Bạn thích phối kiểu nào hơn?";
        const string notice = DraftReviewService.DefaultDisclosure;
        var digest = DomainValidation.ComputeContentApprovalHash(SocialChannel.Threads, product.Id, link.Id, null, text,
            null, null, notice, link.ConvertedUrl, "v1", "fixture");
        var draft = new ContentDraft("test-draft", product.Id, SocialChannel.Threads, null, text, notice, null, digest,
            ReviewStatus.ApprovedDryOnly, true, now, now, now, link.Id, "Fixture", "fixture", "v1",
            AppendedAffiliateUrl: link.ConvertedUrl, AffiliateEligibilityStatus: EligibilityStatus.Confirmed);
        return new(draft, product, link);
    }
}

internal sealed class ThreadsClock : TimeProvider
{
    public TimeSpan Offset { get; set; }
    public override DateTimeOffset GetUtcNow() => DateTimeOffset.UtcNow + Offset;
    public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period) =>
        TimeProvider.System.CreateTimer(callback, state, TimeSpan.FromMilliseconds(5), period);
}
