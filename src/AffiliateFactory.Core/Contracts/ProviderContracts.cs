using System.Text.Json;
using AffiliateFactory.Core.Enums;

namespace AffiliateFactory.Core.Contracts;

public sealed record JsonTask(string Prompt, JsonElement Schema, int MaxOutputTokens);

public sealed class AiError(string message) : Exception(message);

public sealed record AiLimits(int Rpm, int Tpm, int Rpd, int DailyCalls, long DailyTokens)
{
    public const int DefaultInternalDailyCalls = 20;
    public const long DefaultInternalDailyTokens = 50_000;

    public void Validate()
    {
        if (Rpm <= 0 || Tpm <= 0 || Rpd <= 0 || DailyCalls <= 0 || DailyCalls > Rpd || DailyTokens <= 0)
            throw new AiError("Hạn mức cục bộ không hợp lệ hoặc vượt quá RPD đã xác nhận.");
    }
}

public sealed record AiModelSelection(string Id, AiLimits Limits, string VerifiedOnPacificDate);

public sealed record AiCacheEntry(string Hash, JsonElement Result, DateTimeOffset ExpiresUtc);

public sealed record AiMinuteCall(DateTimeOffset AtUtc, int InputTokens);

public sealed class AiDailyUsage
{
    public string Date { get; set; } = "";
    public int Requests { get; set; }
    public int Generations { get; set; }
    public int Hits { get; set; }
    public long Input { get; set; }
    public long Output { get; set; }
    public long Thoughts { get; set; }
    public long Total { get; set; }
    public long Reserved { get; set; }
    public bool Exhausted { get; set; }
}

public sealed class AiProviderState
{
    public AiModelSelection? Model { get; set; }
    public AiCacheEntry? Cache { get; set; }
    public Dictionary<string, AiCacheEntry> CacheEntries { get; set; } = new(StringComparer.Ordinal);
    public AiDailyUsage Usage { get; set; } = new();
    public List<AiMinuteCall> Window { get; set; } = [];
    public DateTimeOffset? RetryAtUtc { get; set; }

    public AiDailyUsage Today(DateTimeOffset nowUtc)
    {
        var pacificDate = Validation.PacificDayHelper.GetPacificDate(nowUtc);
        if (Usage.Date != pacificDate)
            Usage = new AiDailyUsage { Date = pacificDate };
        Window.RemoveAll(call => nowUtc - call.AtUtc >= TimeSpan.FromMinutes(1));
        if (Cache is { } cached && cached.ExpiresUtc <= nowUtc)
            Cache = null;
        if (CacheEntries.Count > 0)
        {
            foreach (var expiredKey in CacheEntries.Where(kv => kv.Value.ExpiresUtc <= nowUtc).Select(kv => kv.Key).ToArray())
                CacheEntries.Remove(expiredKey);
        }
        if (RetryAtUtc <= nowUtc)
            RetryAtUtc = null;
        return Usage;
    }
}

public interface IAIProvider
{
    string Name { get; }
    Task<IReadOnlyList<string>> ListModelsAsync(CancellationToken ct);
    Task<JsonElement> GenerateJsonAsync(string model, JsonTask task, AiLimits limits, CancellationToken ct);
}

public interface IAiStateStore
{
    AiProviderState ReadState();
    void SaveState(AiProviderState state);
}

public sealed record AffiliateProviderCapabilities(
    string ProviderName,
    string ProviderUrl,
    bool ManualLinkImport,
    bool AutomaticConversion,
    bool CommissionLookup,
    bool ClickStatistics,
    bool OrderStatistics,
    bool PublicPromotionEligibility,
    string StatusSummary);

public sealed record CommissionBreakdown(
    decimal? ProductPriceVnd,
    decimal? CommissionPercent,
    decimal? EstimatedGrossCommissionVnd,
    decimal? ProviderReportedEstimatedVnd,
    decimal? ActualConfirmedCommissionVnd,
    decimal? WithdrawableBalanceVnd);

public sealed record AffiliateListing(
    string Url,
    string? Title = null,
    string? Image = null,
    string? Converted = null,
    decimal? Percentage = null,
    decimal? EstimateVnd = null);

public interface IAffiliateProvider
{
    string Name { get; }
    AffiliateProviderCapabilities Capabilities { get; }
    AffiliateListing Import(AffiliateListing input);
}

public sealed record SocialTarget(string Id, string Name);

public sealed record SocialPost(string Text, Uri? Link = null);

public sealed record DiscoveredFacebookPage(
    string Id,
    string Name,
    string AccessToken,
    IReadOnlyList<string> Tasks,
    bool CanCreateContent)
{
    public string Label => $"{Name} · {Id} · {(CanCreateContent ? "CREATE_CONTENT" : "Thiếu quyền")}";
    public override string ToString() => Label;
}

public sealed record FacebookPermissionStatus(string Permission, string Status);

public sealed record RevocationResult(bool LocalCleared, bool RemoteRevoked, string Message);

public sealed class SocialGrant
{
    public string Token { get; set; } = "";
    public DateTimeOffset ExpiresUtc { get; set; }
    public string? VerifiedPageId { get; set; }
    public DateTimeOffset? LongLivedSinceUtc { get; set; }
}

public enum MetaIssue
{
    NotConnected,
    Expired,
    Denied,
    RateLimited,
    ApiFailure,
    BadCallback,
    NoPage,
    NotReady,
    InvalidContent,
    Ambiguous
}

public sealed class MetaException(MetaIssue issue) : Exception(issue.ToString())
{
    public MetaIssue Issue => issue;
}

public interface ISocialPublisher
{
    SocialChannel Service { get; }
    Task<SocialTarget> AccountAsync(CancellationToken ct);
    Task<string> PublishAsync(SocialTarget target, SocialPost post, CancellationToken ct);
}

public sealed record ThreadsAuthorizationSession(
    string AppId,
    Uri RedirectUri,
    string State,
    string CodeVerifier,
    string CodeChallenge,
    string AuthorizationUrl,
    DateTimeOffset ExpiresUtc)
{
    public override string ToString() => "Threads OAuth [REDACTED]";
}

public interface IThreadsAccountAdapter : ISocialPublisher
{
    ThreadsAuthorizationSession CreateAuthorizationSession(string appId, Uri redirectUri, bool usePkce = false);
    void CancelAuthorization(ThreadsAuthorizationSession session);
    Task<SocialTarget> CompleteAuthorizationAsync(ThreadsAuthorizationSession session, string callbackUrl, string appSecret, CancellationToken ct);
    Task<RevocationResult> DisconnectAsync(CancellationToken ct);
}

public interface IFacebookAccountAdapter : ISocialPublisher, IFacebookGateway
{
    Task<IReadOnlyList<DiscoveredFacebookPage>> DiscoverPagesAsync(string userToken, CancellationToken ct);
    Task<IReadOnlyList<FacebookPermissionStatus>> InspectPermissionsAsync(string token, CancellationToken ct);
    Task<SocialTarget> ConnectPageAsync(DiscoveredFacebookPage page, DateTimeOffset expiresUtc, CancellationToken ct);
    Task<RevocationResult> DisconnectAsync(CancellationToken ct);
}

public interface IOpportunitySource
{
    IReadOnlyList<string> Questions { get; }
}

public interface ICredentialStore
{
    string? ReadSecret(string key);
    void WriteSecret(string key, string secret);
    void RemoveSecret(string key);
    bool HasSecret(string key);

    SocialGrant? ReadGrant(SocialChannel service);
    void WriteGrant(SocialChannel service, SocialGrant? grant);
}
