using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Web;
using AffiliateFactory.Core.Contracts;
using AffiliateFactory.Core.Enums;
using AffiliateFactory.Core.Validation;

namespace AffiliateFactory.Infrastructure.Providers;

public sealed class ThreadsLogin
{
    private readonly string state = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
    private readonly Uri redirect;
    private readonly string clientId;
    private readonly DateTimeOffset until = DateTimeOffset.UtcNow.AddMinutes(10);
    private bool consumed;

    public ThreadsLogin(string appId, Uri callback)
    {
        if (!Regex.IsMatch(appId, @"\A[0-9]+\z") || !callback.IsAbsoluteUri || callback.Scheme != "https" ||
            callback.UserInfo != "" || callback.Query != "" || callback.Fragment != "")
        {
            throw new MetaException(MetaIssue.BadCallback);
        }

        clientId = appId;
        redirect = callback;
    }

    public string AuthorizationUrl => "https://threads.com/oauth/authorize?response_type=code" +
        $"&client_id={clientId}&redirect_uri={Uri.EscapeDataString(redirect.AbsoluteUri)}" +
        $"&scope=threads_basic%2Cthreads_content_publish&state={state}";

    public HttpContent ExchangeForm(string finalUrl, string secret)
    {
        if (consumed || DateTimeOffset.UtcNow >= until || string.IsNullOrWhiteSpace(secret) ||
            !Uri.TryCreate(finalUrl, UriKind.Absolute, out var callback) ||
            callback.GetLeftPart(UriPartial.Path) != redirect.AbsoluteUri || callback.UserInfo.Length > 0)
        {
            throw new MetaException(MetaIssue.BadCallback);
        }

        var query = HttpUtility.ParseQueryString(callback.Query);
        if (query["state"] != state || query["error"] != null ||
            query.GetValues("code") is not [var code] || string.IsNullOrWhiteSpace(code))
        {
            throw new MetaException(MetaIssue.BadCallback);
        }

        consumed = true;
        return new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["client_id"] = clientId,
            ["client_secret"] = secret,
            ["code"] = code,
            ["grant_type"] = "authorization_code",
            ["redirect_uri"] = redirect.AbsoluteUri
        });
    }
}

public abstract class MetaClient(SocialChannel channel, ICredentialStore store, HttpMessageHandler? handler)
    : ISocialPublisher, IDisposable
{
    private readonly HttpClient client = new(handler ?? new HttpClientHandler
    {
        AllowAutoRedirect = false,
        UseCookies = false
    })
    {
        BaseAddress = new Uri(channel == SocialChannel.Threads
            ? "https://graph.threads.com/"
            : "https://graph.facebook.com/"),
        Timeout = TimeSpan.FromSeconds(25),
        MaxResponseContentBufferSize = 2 * 1024 * 1024
    };

    public SocialChannel Service => channel;

    protected string Token
    {
        get
        {
            var grant = store.ReadGrant(Service) ?? throw new MetaException(MetaIssue.NotConnected);
            if (grant.ExpiresUtc <= DateTimeOffset.UtcNow) throw new MetaException(MetaIssue.Expired);
            return grant.Token;
        }
    }

    protected async Task<JsonElement> CallAsync(string path, string? token, HttpContent? form, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(form == null ? HttpMethod.Get : HttpMethod.Post, path) { Content = form };
        if (token != null) request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using var response = await client.SendAsync(request, ct);
        var status = (int)response.StatusCode;
        if (status == 429) throw new MetaException(MetaIssue.RateLimited);
        if (status == 401) throw new MetaException(MetaIssue.Expired);
        if (status == 403) throw new MetaException(MetaIssue.Denied);

        var json = JsonSerializer.Deserialize<JsonElement>(await response.Content.ReadAsByteArrayAsync(ct));
        if (json.TryGetProperty("error", out var error))
        {
            var code = error.ValueKind == JsonValueKind.Object &&
                       error.TryGetProperty("code", out var prop) &&
                       prop.ValueKind == JsonValueKind.Number &&
                       prop.TryGetInt32(out var value)
                ? value
                : 0;
            throw new MetaException(code switch
            {
                190 => MetaIssue.Expired,
                10 or 200 => MetaIssue.Denied,
                4 or 17 or 32 or 613 => MetaIssue.RateLimited,
                _ => MetaIssue.ApiFailure
            });
        }

        if (!response.IsSuccessStatusCode) throw new MetaException(MetaIssue.ApiFailure);
        return json;
    }

    protected static string ReadId(JsonElement root)
    {
        var id = root.GetProperty("id").ToString();
        return DomainValidation.IsValidRemotePostId(id) ? id : throw new InvalidDataException();
    }

    protected static SocialTarget ReadProfile(JsonElement data, string nameField) =>
        new(ReadId(data), data.GetProperty(nameField).GetString() ?? throw new InvalidDataException());

    protected async Task<SocialTarget> AcceptAsync(SocialGrant grant, string? expectedId, CancellationToken ct)
    {
        if (grant.ExpiresUtc <= DateTimeOffset.UtcNow) throw new MetaException(MetaIssue.Expired);
        var account = await IdentifyAsync(grant.Token, ct);
        if (expectedId != null && account.Id != expectedId) throw new MetaException(MetaIssue.Denied);
        store.WriteGrant(Service, grant);
        return account;
    }

    protected abstract Task<SocialTarget> IdentifyAsync(string token, CancellationToken ct);
    public Task<SocialTarget> AccountAsync(CancellationToken ct) => IdentifyAsync(Token, ct);
    public abstract Task<string> PublishAsync(SocialTarget target, SocialPost post, CancellationToken ct);
    public void Dispose() => client.Dispose();
}

public sealed class ThreadsClient(ICredentialStore credentials, HttpMessageHandler? handler = null, TimeProvider? clock = null)
    : MetaClient(SocialChannel.Threads, credentials, handler)
{
    protected override async Task<SocialTarget> IdentifyAsync(string token, CancellationToken ct) =>
        ReadProfile(await CallAsync("v1.0/me?fields=id,username", token, null, ct), "username");

    public async Task<SocialTarget> ConnectAsync(ThreadsLogin login, string callback, string appSecret, CancellationToken ct)
    {
        var started = DateTimeOffset.UtcNow;
        var result = await CallAsync("oauth/access_token", null, login.ExchangeForm(callback, appSecret), ct);
        var seconds = result.TryGetProperty("expires_in", out var expires) ? expires.GetInt32() : 3600;
        return await AcceptAsync(new SocialGrant
        {
            Token = result.GetProperty("access_token").GetString() ?? throw new InvalidDataException(),
            ExpiresUtc = started.AddSeconds(Math.Min(seconds, 3600) - 30)
        }, result.GetProperty("user_id").ToString(), ct);
    }

    public override async Task<string> PublishAsync(SocialTarget target, SocialPost post, CancellationToken ct)
    {
        if ((await AccountAsync(ct)).Id != target.Id) throw new MetaException(MetaIssue.Denied);
        var quota = await CallAsync("v1.0/me/threads_publishing_limit?fields=quota_usage,config", Token, null, ct);
        var row = quota.GetProperty("data")[0];
        if (row.GetProperty("quota_usage").GetInt32() >= row.GetProperty("config").GetProperty("quota_total").GetInt32())
            throw new MetaException(MetaIssue.RateLimited);

        var args = new Dictionary<string, string> { ["media_type"] = "TEXT", ["text"] = post.Text };
        if (post.Link != null) args["link_attachment"] = post.Link.AbsoluteUri;
        var container = ReadId(await CallAsync("v1.0/me/threads", Token, new FormUrlEncodedContent(args), ct));

        await Task.Delay(TimeSpan.FromSeconds(30), clock ?? TimeProvider.System, ct);
        var status = await CallAsync($"v1.0/{container}?fields=status", Token, null, ct);
        if (status.GetProperty("status").GetString() != "FINISHED")
            throw new MetaException(MetaIssue.NotReady);

        var publish = new FormUrlEncodedContent(new Dictionary<string, string> { ["creation_id"] = container });
        return ReadId(await CallAsync("v1.0/me/threads_publish", Token, publish, ct));
    }
}

public sealed class FacebookClient(ICredentialStore credentials, HttpMessageHandler? handler = null)
    : MetaClient(SocialChannel.Facebook, credentials, handler)
{
    protected override async Task<SocialTarget> IdentifyAsync(string token, CancellationToken ct) =>
        ReadProfile(await CallAsync("v27.0/me?fields=id,name", token, null, ct), "name");

    public async Task<SocialTarget> SelectPageAsync(string userToken, string pageId, DateTimeOffset expiresUtc, CancellationToken ct)
    {
        if (expiresUtc <= DateTimeOffset.UtcNow) throw new MetaException(MetaIssue.Expired);
        HashSet<string> seen = [];
        string? cursor = null;
        do
        {
            var path = "v27.0/me/accounts?fields=id,name,access_token,tasks&limit=50";
            if (cursor != null) path += "&after=" + Uri.EscapeDataString(cursor);
            var result = await CallAsync(path, userToken, null, ct);
            foreach (var page in result.GetProperty("data").EnumerateArray())
            {
                if (ReadId(page) != pageId) continue;
                if (!page.GetProperty("tasks").EnumerateArray().Any(task =>
                        task.GetString() is "CREATE_CONTENT" or "PROFILE_PLUS_CREATE_CONTENT"))
                {
                    throw new MetaException(MetaIssue.Denied);
                }

                return await AcceptAsync(new SocialGrant
                {
                    Token = page.GetProperty("access_token").GetString() ?? throw new InvalidDataException(),
                    ExpiresUtc = expiresUtc
                }, pageId, ct);
            }

            cursor = result.TryGetProperty("paging", out var paging) && paging.TryGetProperty("next", out _)
                ? paging.GetProperty("cursors").GetProperty("after").GetString()
                : null;
        } while (!string.IsNullOrEmpty(cursor) && seen.Add(cursor) && seen.Count <= 10);

        throw new MetaException(MetaIssue.NoPage);
    }

    public override async Task<string> PublishAsync(SocialTarget target, SocialPost post, CancellationToken ct)
    {
        var page = await AccountAsync(ct);
        if (page.Id != target.Id) throw new MetaException(MetaIssue.Denied);
        var args = new Dictionary<string, string> { ["message"] = post.Text };
        if (post.Link != null) args["link"] = post.Link.AbsoluteUri;
        return ReadId(await CallAsync($"v27.0/{page.Id}/feed", Token, new FormUrlEncodedContent(args), ct));
    }
}
