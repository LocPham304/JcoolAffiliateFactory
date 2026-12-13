using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Web;
using AffiliateFactory.Core.Contracts;

namespace AffiliateFactory.Integration.Tests;

internal sealed class FacebookFixture : HttpMessageHandler, ILocalOAuthCallbackService
{
    internal string User { get; } = Guid.NewGuid().ToString("N");
    internal string Page { get; } = Guid.NewGuid().ToString("N");
    internal bool BadState { get; set; }
    internal bool Missing { get; set; }
    internal int Status { get; set; } = 200;
    internal string? Destination { get; private set; }
    internal int Sends { get; private set; }
    internal string? Message { get; private set; }
    internal byte[]? Photo { get; private set; }
    internal bool LostResponse { get; set; }

    public LocalOAuthReadiness Inspect(Uri redirect) => new(true, true, true, true, "HTTPS · QA");
    public Task<OAuthCallbackResult> ReceiveAsync(OAuthCallbackSession session, Action onListening, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        onListening();
        var state = BadState ? "bad" : session.State;
        return Task.FromResult(new OAuthCallbackResult($"{session.Redirect}?state={state}&code=example", false));
    }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        var uri = request.RequestUri!;
        if (uri.Host != "graph.facebook.com" || uri.Query.Contains(User) || uri.Query.Contains(Page))
            throw new InvalidOperationException();
        static HttpResponseMessage Json(object data, int status = 200) =>
            new((HttpStatusCode)status) { Content = JsonContent.Create(data) };
        var auth = request.Headers.Authorization?.Parameter;
        if (uri.AbsolutePath == "/v27.0/oauth/access_token" && request.Method == HttpMethod.Post)
            return Json(new { access_token = User, expires_in = 3600 });
        if (auth != User && auth != Page) return Json(new { }, 401);
        var post = new { id = "777_888", from = new { id = "777" }, message = Message,
            created_time = DateTimeOffset.UtcNow, permalink_url = "https://www.facebook.com/777/posts/888" };
        switch (uri.AbsolutePath)
        {
            case "/v27.0/me" when auth == User: return Json(new { id = "100", name = "QA Operator" });
            case "/v27.0/me": return Json(new { id = "777", name = "Trang mẫu QA" });
            case "/v27.0/me/accounts" when auth == User:
                return Json(new { data = new[] { new { id = "777", name = "Trang mẫu QA", tasks = new[] { "CREATE_CONTENT" }, access_token = Page } } });
            case "/v27.0/me/permissions" when auth == User:
                return Json(new { data = FacebookPolicy.Scope.Split(',').Take(Missing ? 2 : 3)
                    .Select(permission => new { permission, status = "granted" }) });
            case "/v27.0/777/feed" or "/v27.0/777/photos" when auth == Page && request.Method == HttpMethod.Post:
                Sends++;
                if (request.Content is MultipartFormDataContent parts)
                {
                    Message = await parts.Single(p => p.Headers.ContentDisposition?.Name?.Trim('"') == "caption").ReadAsStringAsync(ct);
                    Photo = await parts.Single(p => p.Headers.ContentDisposition?.Name?.Trim('"') == "source").ReadAsByteArrayAsync(ct);
                }
                else
                {
                    var form = HttpUtility.ParseQueryString(await request.Content!.ReadAsStringAsync(ct));
                    Destination = form["link"];
                    Message = form["message"];
                }
                if (LostResponse) throw new HttpRequestException();
                if (Status != 200) return Json(new { }, Status);
                return Photo != null ? Json(new { id = "999", post_id = post.id }) : Json(new { post.id });
            case "/v27.0/777_888" when auth == Page: return Json(post);
            case "/v27.0/777/published_posts" when auth == Page: return Json(new { data = new[] { post } });
            default: throw new InvalidOperationException();
        }
    }
}
