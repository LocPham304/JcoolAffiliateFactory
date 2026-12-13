using System.Globalization;
using System.Text.Json;
using AffiliateFactory.Core.Contracts;
using AffiliateFactory.Core.Enums;
using AffiliateFactory.Core.Validation;

namespace AffiliateFactory.Infrastructure.Providers;

public sealed partial class ThreadsClient
{
    public async Task<IThreadsSession> OpenAsync(string expectedId, CancellationToken ct)
    {
        var token = Token;
        var profile = await IdentifyAsync(token, ct);
        if (profile.Id != expectedId) throw new MetaException(MetaIssue.Denied);
        return new Session(this, profile.Id, token);
    }

    // Long-lived exchange belongs on a trusted server. A first refresh also verifies the imported grant.
    public async Task RefreshAsync(string expectedId, string? serverToken, CancellationToken ct)
    {
        var now = (clock ?? TimeProvider.System).GetUtcNow();
        var grant = CredentialStore.ReadGrant(Service) ?? throw new MetaException(MetaIssue.NotConnected);
        if (string.IsNullOrWhiteSpace(serverToken) &&
            (grant.LongLivedSinceUtc == null || grant.LongLivedSinceUtc > now.AddHours(-24) || grant.ExpiresUtc <= now))
            throw new MetaException(MetaIssue.NotReady);
        var source = string.IsNullOrWhiteSpace(serverToken) ? grant.Token : serverToken.Trim();
        if ((await IdentifyAsync(source, ct)).Id != expectedId) throw new MetaException(MetaIssue.Denied);
        var json = await CallAsync("refresh_access_token?grant_type=th_refresh_token", source, null, ct);
        var updated = new SocialGrant
        {
            Token = json.GetProperty("access_token").GetString() ?? throw new InvalidDataException(),
            ExpiresUtc = now.AddSeconds(Math.Min(json.GetProperty("expires_in").GetInt32(), 60 * 86400) - 30),
            LongLivedSinceUtc = now
        };
        await AcceptAsync(updated, expectedId, ct);
    }

    private sealed class Session(ThreadsClient client, string account, string token) : IThreadsSession
    {
        public string AccountId => account;

        private Task<JsonElement> Request(string path, Dictionary<string,string>? body, CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            if (client.Token != token) throw new MetaException(MetaIssue.NotConnected);
            return client.CallAsync("v1.0/" + path, token, body == null ? null : new FormUrlEncodedContent(body), ct);
        }

        public async Task<ThreadsQuota> CheckQuotaAsync(CancellationToken ct)
        {
            var json = await Request($"{account}/threads_publishing_limit?fields=quota_usage,config", null, ct);
            var row = json.GetProperty("data")[0];
            var used = row.GetProperty("quota_usage").GetInt32();
            var total = row.GetProperty("config").GetProperty("quota_total").GetInt32();
            if (total < 0 || used < 0) throw new MetaException(MetaIssue.ApiFailure);
            return new(used, total);
        }

        public async Task<string> CreateTextAsync(string text, bool aiGenerated, CancellationToken ct)
        {
            Dictionary<string,string> form = new() { ["media_type"] = "TEXT", ["text"] = text };
            if (aiGenerated) form["is_made_with_ai"] = "true";
            return ReadId(await Request($"{account}/threads", form, ct));
        }

        private static string Id(string id) => DomainValidation.IsValidRemotePostId(id) ? id : throw new InvalidDataException();

        public async Task<string> StatusAsync(string container, CancellationToken ct) =>
            (await Request($"{Id(container)}?fields=status", null, ct)).GetProperty("status").GetString() ?? "";

        public async Task<string> PublishContainerAsync(string container, CancellationToken ct) =>
            ReadId(await Request($"{account}/threads_publish", new() { ["creation_id"] = Id(container) }, ct));

        private static ThreadsPostResult ReadPost(JsonElement value)
        {
            string? permalink = null;
            if (value.TryGetProperty("permalink", out var p) && Uri.TryCreate(p.GetString(), UriKind.Absolute, out var link)
                && ThreadsText.SafePermalink(link)) permalink = link.AbsoluteUri;
            DateTimeOffset? at = value.TryGetProperty("timestamp", out var time) &&
                DateTimeOffset.TryParse(time.GetString(), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var parsed)
                ? parsed.ToUniversalTime() : null;
            return new(ReadId(value), permalink, at);
        }

        public async Task<ThreadsPostResult> VerifyPostAsync(string postId, CancellationToken ct)
        {
            var result = ReadPost(await Request($"{Id(postId)}?fields=id,permalink,timestamp", null, ct));
            if (result.Id != postId) throw new MetaException(MetaIssue.Ambiguous);
            return result;
        }

        public async Task<ThreadsPostResult?> FindPublishedAsync(string container, string digest, DateTimeOffset since, CancellationToken ct)
        {
            if (await StatusAsync(container, ct) != "PUBLISHED") return null;
            var recent = await Request($"{account}/threads?fields=id,text,timestamp,permalink&limit=25", null, ct);
            var matches = recent.GetProperty("data").EnumerateArray()
                .Where(p => p.TryGetProperty("text", out var text) && ThreadsText.Hash(text.GetString() ?? "") == digest)
                .Select(ReadPost).Where(p => p.PublishedUtc >= since && p.PublishedUtc <= since.AddMinutes(10)).ToArray();
            return matches.Length == 1 ? await VerifyPostAsync(matches[0].Id, ct) : null;
        }
    }
}
