using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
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
    private readonly string codeVerifier;
    private readonly string codeChallenge;
    private readonly bool usePkce;
    private readonly Uri redirect;
    private readonly string clientId;
    private readonly DateTimeOffset until = DateTimeOffset.UtcNow.AddMinutes(10);
    private bool consumed;

    public ThreadsLogin(string appId, Uri callback, bool usePkce = false)
    {
        if (!Regex.IsMatch(appId, @"\A[0-9]+\z") || !callback.IsAbsoluteUri || callback.Scheme != "https" ||
            callback.IsLoopback || callback.UserInfo != "" || callback.Query != "" || callback.Fragment != "")
        {
            throw new MetaException(MetaIssue.BadCallback);
        }

        clientId = appId;
        redirect = callback;
        this.usePkce = usePkce;
        codeVerifier = Base64Url(RandomNumberGenerator.GetBytes(32));
        codeChallenge = Base64Url(SHA256.HashData(Encoding.ASCII.GetBytes(codeVerifier)));
    }

    public ThreadsAuthorizationSession ToSession() => new(
        clientId,
        redirect,
        state,
        usePkce ? codeVerifier : "",
        usePkce ? codeChallenge : "",
        AuthorizationUrl,
        until);

    public string AuthorizationUrl =>
        "https://threads.com/oauth/authorize?response_type=code" +
        $"&client_id={clientId}&redirect_uri={Uri.EscapeDataString(redirect.AbsoluteUri)}" +
        $"&scope=threads_basic%2Cthreads_content_publish&state={state}" +
        (usePkce ? $"&code_challenge={codeChallenge}&code_challenge_method=S256" : "");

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
        var fields = new Dictionary<string, string>
        {
            ["client_id"] = clientId,
            ["client_secret"] = secret,
            ["code"] = code,
            ["grant_type"] = "authorization_code",
            ["redirect_uri"] = redirect.AbsoluteUri
        };
        if (usePkce)
            fields["code_verifier"] = codeVerifier;

        return new FormUrlEncodedContent(fields);
    }

    public static HttpContent ExchangeFromSession(ThreadsAuthorizationSession session, string finalUrl, string secret, DateTimeOffset nowUtc)
    {
        if (nowUtc >= session.ExpiresUtc || string.IsNullOrWhiteSpace(secret) ||
            !Uri.TryCreate(finalUrl, UriKind.Absolute, out var callback) ||
            callback.GetLeftPart(UriPartial.Path) != session.RedirectUri.AbsoluteUri || callback.UserInfo.Length > 0)
        {
            throw new MetaException(MetaIssue.BadCallback);
        }

        var query = HttpUtility.ParseQueryString(callback.Query);
        if (query["state"] != session.State || query["error"] != null ||
            query.GetValues("code") is not [var code] || string.IsNullOrWhiteSpace(code))
        {
            throw new MetaException(MetaIssue.BadCallback);
        }

        var fields = new Dictionary<string, string>
        {
            ["client_id"] = session.AppId,
            ["client_secret"] = secret,
            ["code"] = code,
            ["grant_type"] = "authorization_code",
            ["redirect_uri"] = session.RedirectUri.AbsoluteUri
        };
        if (!string.IsNullOrWhiteSpace(session.CodeVerifier))
            fields["code_verifier"] = session.CodeVerifier;

        return new FormUrlEncodedContent(fields);
    }

    private static string Base64Url(byte[] bytes) =>
        Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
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

    private long facebookResumeAt;
    private MetaException Limited(HttpResponseMessage response)
    {
        if (channel == SocialChannel.Facebook)
        {
            var now = DateTimeOffset.UtcNow;
            var hint = response.Headers.RetryAfter;
            var resume = hint?.Date ?? now.Add(hint?.Delta ?? TimeSpan.FromMinutes(1));
            Interlocked.Exchange(ref facebookResumeAt, Math.Max(resume.UtcTicks, now.AddSeconds(1).UtcTicks));
        }
        return new MetaException(MetaIssue.RateLimited);
    }

    protected ICredentialStore CredentialStore => store;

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

    protected async Task<JsonElement> CallAsync(string path, string? token, HttpContent? form, CancellationToken ct) =>
        await SendRawAsync(form == null ? HttpMethod.Get : HttpMethod.Post, path, token, form, ct);

    protected async Task<JsonElement> SendRawAsync(HttpMethod method, string path, string? token, HttpContent? content, CancellationToken ct)
    {
        if (channel == SocialChannel.Facebook && DateTimeOffset.UtcNow.UtcTicks < Interlocked.Read(ref facebookResumeAt))
            throw new MetaException(MetaIssue.RateLimited);
        using var request = new HttpRequestMessage(method, path) { Content = content };
        if (token != null) request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using var response = await client.SendAsync(request, ct);
        var status = (int)response.StatusCode;
        if (status >= 500 || status == 408)
            throw new MetaException(MetaIssue.Ambiguous);
        if (status == 429) throw Limited(response);
        if (status == 401) throw new MetaException(MetaIssue.Expired);
        if (status == 403) throw new MetaException(MetaIssue.Denied);

        var bytes = await response.Content.ReadAsByteArrayAsync(ct);
        var json = bytes.Length == 0
            ? JsonSerializer.SerializeToElement(new { success = response.IsSuccessStatusCode })
            : JsonSerializer.Deserialize<JsonElement>(bytes);
        if (json.ValueKind == JsonValueKind.Object && json.TryGetProperty("error", out var error))
        {
            var code = error.ValueKind == JsonValueKind.Object &&
                       error.TryGetProperty("code", out var prop) &&
                       prop.ValueKind == JsonValueKind.Number &&
                       prop.TryGetInt32(out var value)
                ? value
                : 0;
            if (channel == SocialChannel.Facebook && code is 4 or 17 or 32 or 613 or 80001)
                throw Limited(response);
            if (channel == SocialChannel.Facebook && code == 506) throw new MetaException(MetaIssue.Ambiguous);
            throw new MetaException(code switch
            {
                102 or 190 => MetaIssue.Expired,
                10 or (>= 200 and <= 299) => MetaIssue.Denied,
                100 or 506 => MetaIssue.InvalidContent,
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
        new(ReadId(data), data.GetProperty(nameField).GetString() is { } name && !string.IsNullOrWhiteSpace(name)
            ? name : throw new InvalidDataException());

    protected async Task<SocialTarget> AcceptAsync(SocialGrant grant, string? expectedId, CancellationToken ct)
    {
        if (grant.ExpiresUtc <= DateTimeOffset.UtcNow) throw new MetaException(MetaIssue.Expired);
        var account = await IdentifyAsync(grant.Token, ct);
        if (expectedId != null && account.Id != expectedId) throw new MetaException(MetaIssue.Denied);
        ct.ThrowIfCancellationRequested();
        store.WriteGrant(Service, grant);
        return account;
    }

    protected abstract Task<SocialTarget> IdentifyAsync(string token, CancellationToken ct);
    public Task<SocialTarget> AccountAsync(CancellationToken ct) => IdentifyAsync(Token, ct);
    public abstract Task<string> PublishAsync(SocialTarget target, SocialPost post, CancellationToken ct);
    public void Dispose() => client.Dispose();
}

public sealed partial class ThreadsClient(ICredentialStore credentials, HttpMessageHandler? handler = null, TimeProvider? clock = null)
    : MetaClient(SocialChannel.Threads, credentials, handler), IThreadsAccountAdapter, IThreadsGateway
{
    private ThreadsAuthorizationSession? pending;

    protected override async Task<SocialTarget> IdentifyAsync(string token, CancellationToken ct) =>
        ReadProfile(await CallAsync("v1.0/me?fields=id,username", token, null, ct), "username");

    public ThreadsAuthorizationSession CreateAuthorizationSession(string appId, Uri redirectUri, bool usePkce = false) =>
        pending = new ThreadsLogin(appId, redirectUri, usePkce).ToSession();

    public void CancelAuthorization(ThreadsAuthorizationSession session) =>
        Interlocked.CompareExchange(ref pending, null, session);

    public async Task<SocialTarget> CompleteAuthorizationAsync(
        ThreadsAuthorizationSession session,
        string callbackUrl,
        string appSecret,
        CancellationToken ct)
    {
        var now = (clock ?? TimeProvider.System).GetUtcNow();
        if (!ReferenceEquals(Interlocked.CompareExchange(ref pending, null, session), session))
            throw new MetaException(MetaIssue.BadCallback);

        using var form = ThreadsLogin.ExchangeFromSession(session, callbackUrl, appSecret, now);
        var result = await CallAsync("oauth/access_token", null, form, ct);
        var seconds = result.TryGetProperty("expires_in", out var expires) ? expires.GetInt32() : 3600;
        return await AcceptAsync(new SocialGrant
        {
            Token = result.GetProperty("access_token").GetString() ?? throw new InvalidDataException(),
            ExpiresUtc = now.AddSeconds(Math.Min(seconds, 3600) - 30)
        }, result.GetProperty("user_id").ToString(), ct);
    }

    public Task<RevocationResult> DisconnectAsync(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        Interlocked.Exchange(ref pending, null);
        CredentialStore.WriteGrant(SocialChannel.Threads, null);
        return Task.FromResult(new RevocationResult(
            LocalCleared: true,
            RemoteRevoked: false,
            Message: "Đã xóa token Threads khỏi kho DPAPI cục bộ. Thu hồi quyền từ xa tại cài đặt ứng dụng Threads nếu cần."));
    }

    // Legacy ISocialPublisher cannot carry a T09 approval or a durable container checkpoint.
    public override Task<string> PublishAsync(SocialTarget target, SocialPost post, CancellationToken ct) =>
        throw new InvalidOperationException("Dùng quy trình duyệt và đăng trong D06.");
}

public sealed partial class FacebookClient(ICredentialStore credentials, HttpMessageHandler? handler = null)
    : MetaClient(SocialChannel.Facebook, credentials, handler), IFacebookAccountAdapter
{
    protected override async Task<SocialTarget> IdentifyAsync(string token, CancellationToken ct) =>
        ReadProfile(await CallAsync("v27.0/me?fields=id,name", token, null, ct), "name");

    public async Task<IReadOnlyList<DiscoveredFacebookPage>> DiscoverPagesAsync(string userToken, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(userToken))
            throw new MetaException(MetaIssue.NotConnected);

        candidates.Clear();
        permissionsChecked = false;
        discoveryToken = null;
        discoveryUntil = DateTimeOffset.UtcNow.AddMinutes(60);
        List<DiscoveredFacebookPage> pages = [];
        HashSet<string> seen = [];
        string? cursor = null;
        do
        {
            var path = "v27.0/me/accounts?fields=id,name,access_token,tasks&limit=50";
            if (cursor != null) path += "&after=" + Uri.EscapeDataString(cursor);
            var result = await CallAsync(path, userToken, null, ct);
            if (result.TryGetProperty("data", out var data) && data.ValueKind == JsonValueKind.Array)
            {
                foreach (var page in data.EnumerateArray())
                {
                    var id = ReadId(page);
                    var name = page.TryGetProperty("name", out var n) ? (n.GetString() ?? id) : id;
                    var accessToken = page.TryGetProperty("access_token", out var tok) ? (tok.GetString() ?? "") : "";
                    var tasks = page.TryGetProperty("tasks", out var t) && t.ValueKind == JsonValueKind.Array
                        ? t.EnumerateArray().Select(x => x.GetString() ?? "").Where(x => x.Length > 0).ToArray()
                        : [];
                    var canCreate = tasks.Any(x => x is "CREATE_CONTENT" or "PROFILE_PLUS_CREATE_CONTENT");
                    var candidate = new DiscoveredFacebookPage(id, name, "", tasks, canCreate && accessToken.Length > 0);
                    pages.Add(candidate);
                    if (candidate.CanCreateContent) candidates.Add(candidate, accessToken);
                }
            }

            cursor = result.TryGetProperty("paging", out var paging) &&
                     paging.TryGetProperty("next", out _) &&
                     paging.TryGetProperty("cursors", out var cursors) &&
                     cursors.TryGetProperty("after", out var after)
                ? after.GetString()
                : null;
        } while (!string.IsNullOrEmpty(cursor) && seen.Add(cursor) && seen.Count <= 10);

        discoveryToken = userToken;
        return pages;
    }

    public async Task<IReadOnlyList<FacebookPermissionStatus>> InspectPermissionsAsync(string token, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(token))
            throw new MetaException(MetaIssue.NotConnected);

        var result = await CallAsync("v27.0/me/permissions", token, null, ct);
        List<FacebookPermissionStatus> list = [];
        if (result.TryGetProperty("data", out var data) && data.ValueKind == JsonValueKind.Array)
        {
            foreach (var row in data.EnumerateArray())
            {
                var perm = row.TryGetProperty("permission", out var p) ? p.GetString() : null;
                var status = row.TryGetProperty("status", out var s) ? s.GetString() : null;
                if (!string.IsNullOrWhiteSpace(perm) && !string.IsNullOrWhiteSpace(status))
                    list.Add(new FacebookPermissionStatus(perm, status));
            }
        }
        if (discoveryToken == token && !FacebookPolicy.Granted(list)) candidates.Clear();
        if (discoveryToken == token) permissionsChecked = FacebookPolicy.Granted(list);
        return list;
    }

    private bool permissionsChecked;
    public async Task<SocialTarget> ConnectPageAsync(DiscoveredFacebookPage page, DateTimeOffset expiresUtc, CancellationToken ct)
    {
        if (expiresUtc <= DateTimeOffset.UtcNow) throw new MetaException(MetaIssue.Expired);
        if (!permissionsChecked || !candidates.TryGetValue(page, out var token) || discoveryToken == null)
            throw new MetaException(MetaIssue.Denied);
        var target = await AcceptAsync(new SocialGrant
        {
            Token = token, VerifiedPageId = page.Id,
            ExpiresUtc = expiresUtc < discoveryUntil ? expiresUtc : discoveryUntil
        }, page.Id, ct);
        revokeToken = discoveryToken;
        revokePageId = page.Id;
        discoveryToken = null;
        candidates.Clear();
        return target;
    }

    public async Task<SocialTarget> SelectPageAsync(string userToken, string pageId, DateTimeOffset expiresUtc, CancellationToken ct)
    {
        if (expiresUtc <= DateTimeOffset.UtcNow) throw new MetaException(MetaIssue.Expired);
        var pages = await DiscoverPagesAsync(userToken, ct);
        await InspectPermissionsAsync(userToken, ct);
        var match = pages.FirstOrDefault(p => p.Id == pageId) ?? throw new MetaException(MetaIssue.NoPage);
        return await ConnectPageAsync(match, expiresUtc, ct);
    }

    public async Task<RevocationResult> DisconnectAsync(CancellationToken ct)
    {
        var existing = CredentialStore.ReadGrant(SocialChannel.Facebook);
        var remoteRevoked = false;
        if (revokeToken != null && revokePageId == existing?.VerifiedPageId && existing is { Token.Length: > 0 } && existing.ExpiresUtc > DateTimeOffset.UtcNow)
        {
            try
            {
                var result = await SendRawAsync(HttpMethod.Delete, "v27.0/me/permissions", revokeToken, null, ct);
                remoteRevoked = result.ValueKind == JsonValueKind.True ||
                    result.ValueKind == JsonValueKind.Object && result.TryGetProperty("success", out var ok) && ok.ValueKind == JsonValueKind.True;
            }
            catch (Exception)
            {
                remoteRevoked = false;
            }
        }

        candidates.Clear();
        revokePageId = revokeToken = discoveryToken = null;
        CredentialStore.WriteGrant(SocialChannel.Facebook, null);
        return new RevocationResult(
            LocalCleared: true,
            RemoteRevoked: remoteRevoked,
            Message: remoteRevoked
                ? "Đã thu hồi quyền trên Meta và xóa Page Token cục bộ."
                : "Đã xóa Page Token khỏi kho DPAPI cục bộ. Chưa xác nhận thu hồi phía Meta — hãy kiểm tra tại cài đặt Business Integrations trên Facebook.");
    }

    // Legacy ISocialPublisher cannot carry a single-use Facebook approval.
    public override Task<string> PublishAsync(SocialTarget target, SocialPost post, CancellationToken ct) =>
        throw new MetaException(MetaIssue.Denied);
}
