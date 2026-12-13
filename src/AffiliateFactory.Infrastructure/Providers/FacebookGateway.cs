using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Web;
using AffiliateFactory.Core.Contracts;
using AffiliateFactory.Core.Validation;

namespace AffiliateFactory.Infrastructure.Providers;

public sealed partial class FacebookClient
{
    private readonly SemaphoreSlim login = new(1, 1);
    private string? revokeToken;
    private string? revokePageId;
    private string? discoveryToken;
    private DateTimeOffset discoveryUntil;
    private readonly Dictionary<DiscoveredFacebookPage,string> candidates = new(ReferenceEqualityComparer.Instance);

    public async Task<FacebookLoginResult> LoginAsync(string appId, string configId, string secret,
        ILocalOAuthCallbackService callbacks, Action<string> open, CancellationToken ct)
    {
        if (!Regex.IsMatch(appId, @"\A[0-9]{1,32}\z") || string.IsNullOrWhiteSpace(secret) ||
            !Regex.IsMatch(configId, @"\A[0-9]{0,32}\z") || !login.Wait(0))
            throw new MetaException(MetaIssue.BadCallback);
        try
        {
            candidates.Clear();
            discoveryToken = null;
            var session = new OAuthCallbackSession(new(FacebookPolicy.Redirect),
                Convert.ToHexString(RandomNumberGenerator.GetBytes(32)), DateTimeOffset.UtcNow.AddMinutes(10));
            var url = $"https://www.facebook.com/v27.0/dialog/oauth?client_id={appId}&response_type=code" +
                $"&redirect_uri={Uri.EscapeDataString(FacebookPolicy.Redirect)}&state={session.State}" +
                (configId.Length == 0 ? "&scope=" + Uri.EscapeDataString(FacebookPolicy.Scope) : "&config_id=" + configId);
            var result = await callbacks.ReceiveAsync(session, () => open(url), ct);
            if (result.Denied) throw new MetaException(MetaIssue.Denied);
            if (DateTimeOffset.UtcNow >= session.ExpiresUtc ||
                !Uri.TryCreate(result.Callback, UriKind.Absolute, out var uri) || uri.UserInfo != "" || uri.Fragment != "" ||
                uri.GetLeftPart(UriPartial.Path) != FacebookPolicy.Redirect)
                throw new MetaException(MetaIssue.BadCallback);
            var query = HttpUtility.ParseQueryString(uri.Query);
            if (query.GetValues("state") is not [var state] || state != session.State ||
                query["error"] != null || query.GetValues("code") is not [var code] || string.IsNullOrWhiteSpace(code))
                throw new MetaException(MetaIssue.BadCallback);
            // Exchange only in this local HTTPS handler. Never put credentials in the URL.
            using var form = new FormUrlEncodedContent(new Dictionary<string,string>
            {
                ["client_id"] = appId, ["client_secret"] = secret, ["redirect_uri"] = FacebookPolicy.Redirect,
                ["code"] = code, ["grant_type"] = "authorization_code"
            });
            var start = DateTimeOffset.UtcNow;
            var grant = await CallAsync("v27.0/oauth/access_token", null, form, ct);
            var token = grant.GetProperty("access_token").GetString();
            if (string.IsNullOrWhiteSpace(token) || !grant.TryGetProperty("expires_in", out var expiry) ||
                !expiry.TryGetInt32(out var seconds) || seconds <= 30) throw new MetaException(MetaIssue.Expired);
            var user = await IdentifyAsync(token, ct);
            return new(user, token, start.AddSeconds(Math.Min(seconds, 3600) - 30));
        }
        finally { login.Release(); }
    }

    public async Task<byte[]?> PictureAsync(CancellationToken ct)
    {
        var response = await CallAsync("v27.0/me/picture?type=square&redirect=false", Token, null, ct);
        if (!Uri.TryCreate(response.GetProperty("data").GetProperty("url").GetString(), UriKind.Absolute, out var url) ||
            url.Scheme != "https" || !url.IsDefaultPort || url.UserInfo != "" ||
            !(url.Host.EndsWith(".fbcdn.net", StringComparison.OrdinalIgnoreCase) ||
              url.Host.EndsWith(".facebook.com", StringComparison.OrdinalIgnoreCase))) return null;
        using var client = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false })
            { Timeout = TimeSpan.FromSeconds(5), MaxResponseContentBufferSize = 256 * 1024 };
        return await client.GetByteArrayAsync(url, ct);
    }

    public async Task<IFacebookSession> OpenPageAsync(string pageId, CancellationToken ct)
    {
        var grant = CredentialStore.ReadGrant(Service) ?? throw new MetaException(MetaIssue.NotConnected);
        if (grant.ExpiresUtc <= DateTimeOffset.UtcNow) throw new MetaException(MetaIssue.Expired);
        if (grant.VerifiedPageId != pageId || !Regex.IsMatch(pageId, @"\A[0-9]+\z") ||
            (await IdentifyAsync(grant.Token, ct)).Id != pageId) throw new MetaException(MetaIssue.Denied);
        // User tokens are transient. After restart the Page token and /me remain authoritative.
        if (revokePageId == pageId && revokeToken is { } user &&
            !FacebookPolicy.Granted(await InspectPermissionsAsync(user, ct)))
            throw new MetaException(MetaIssue.Denied);
        return new Session(this, pageId, grant);
    }

    private sealed class Session(FacebookClient api, string page, SocialGrant grant) : IFacebookSession
    {
        public async Task<string> SendAsync(string text, string? url, FacebookPhoto? photo, CancellationToken ct)
        {
            if (grant.ExpiresUtc <= DateTimeOffset.UtcNow || api.Token != grant.Token)
                throw new MetaException(MetaIssue.Expired);
            var path = $"v27.0/{page}/";
            if (photo == null)
            {
                var fields = new Dictionary<string,string> { ["message"] = text };
                if (url != null) fields["link"] = url;
                return ReadId(await api.CallAsync(path + "feed", grant.Token, new FormUrlEncodedContent(fields), ct));
            }
            using var form = new MultipartFormDataContent();
            var bytes = new ByteArrayContent(photo.Bytes);
            bytes.Headers.ContentType = new MediaTypeHeaderValue(photo.Mime);
            form.Add(bytes, "source", photo.Mime == "image/png" ? "image.png" : "image.jpg");
            form.Add(new StringContent(text), "caption");
            var response = await api.CallAsync(path + "photos", grant.Token, form, ct);
            // The photo object id alone is not proof of a published feed post.
            return response.TryGetProperty("post_id", out var post) && DomainValidation.IsValidRemotePostId(post.ToString())
                ? post.ToString() : throw new MetaException(MetaIssue.Ambiguous);
        }

        public async Task<FacebookResult?> ReadAsync(PublishingOperation item, CancellationToken ct)
        {
            const string fields = "id,from,message,permalink_url,created_time";
            FacebookResult? Match(JsonElement row)
            {
                var id = ReadId(row);
                if (item.PostId != null && item.PostId != id || row.GetProperty("from").GetProperty("id").ToString() != page ||
                    !row.TryGetProperty("message", out var message) ||
                    ThreadsText.Hash(message.GetString() ?? "") != item.MessageHash ||
                    !DateTimeOffset.TryParse(row.GetProperty("created_time").GetString(), out var time) ||
                    time < item.CreatedUtc.AddSeconds(-30) || time > item.CreatedUtc.AddMinutes(10)) return null;
                string? link = row.TryGetProperty("permalink_url", out var u) ? u.GetString() : null;
                if (!Uri.TryCreate(link, UriKind.Absolute, out var uri) || uri.Scheme != "https" || !uri.IsDefaultPort ||
                    uri.UserInfo != "" || uri.Host is not ("www.facebook.com" or "facebook.com" or "m.facebook.com") ||
                    uri.Query.Contains("access_token", StringComparison.OrdinalIgnoreCase)) link = null;
                return new(id, time, link);
            }

            if (item.PostId is { } key && DomainValidation.IsValidRemotePostId(key))
                return Match(await api.CallAsync($"v27.0/{key}?fields={fields}", grant.Token, null, ct));
            // Without a post ID never infer photo/link identity from caption alone.
            if (item.PostKind != "Text") return null;
            var result = await api.CallAsync($"v27.0/{page}/published_posts?fields={fields},attachments&limit=50&since={item.CreatedUtc.AddSeconds(-30).ToUnixTimeSeconds()}", grant.Token, null, ct);
            var hits = result.GetProperty("data").EnumerateArray().Where(r => !r.TryGetProperty("attachments", out _))
                .Select(Match).OfType<FacebookResult>().Take(2).ToArray();
            return hits.Length == 1 ? hits[0] : null;
        }
    }
}
