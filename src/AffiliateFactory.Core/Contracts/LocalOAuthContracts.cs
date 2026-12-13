namespace AffiliateFactory.Core.Contracts;

public sealed record LocalOAuthReadiness(bool Hosts, bool Port, bool Mkcert, bool Certificate, string Guidance)
{
    public bool Ready => Hosts && Port && Certificate;
}

public sealed record OAuthCallbackSession(Uri Redirect, string State, DateTimeOffset ExpiresUtc)
{
    public override string ToString() => "OAuth session [REDACTED]";
}

public sealed record OAuthCallbackResult(string? Callback, bool Denied)
{
    public override string ToString() => "OAuth result [REDACTED]";
}

public sealed class LocalOAuthException(string safeMessage) : Exception(safeMessage);

public interface ILocalOAuthCallbackService
{
    LocalOAuthReadiness Inspect(Uri redirect);
    Task<OAuthCallbackResult> ReceiveAsync(OAuthCallbackSession session, Action onListening, CancellationToken ct);
}
