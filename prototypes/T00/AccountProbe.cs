namespace T00;

// Lab boundary only. A real adapter would own the provider's approved OAuth flow and revocation.
internal interface IAccountAuthority
{
    Task<Grant> AuthorizeAsync(CancellationToken ct);
    Task<bool> IsActiveAsync(string token, CancellationToken ct);
    Task RevokeAsync(string token, CancellationToken ct);
}

internal sealed class Grant
{
    public required string Token { get; init; }
    public required DateTimeOffset Expires { get; init; }
}

internal enum Connection { Disconnected, Connected, Expired, Revoked }

internal sealed class AccountProbe(Vault vault, IAccountAuthority authority, TimeProvider clock)
{
    public async Task ConnectAsync(CancellationToken ct)
    {
        var grant = await authority.AuthorizeAsync(ct);
        if (grant.Expires <= clock.GetUtcNow() || !await authority.IsActiveAsync(grant.Token, ct))
            throw new AiError("Authorization failed.");
        vault.State.Session = grant;
        vault.Save();
    }

    public async Task<Connection> StatusAsync(CancellationToken ct)
    {
        if (vault.State.Session is not { } grant) return Connection.Disconnected;
        if (grant.Expires <= clock.GetUtcNow()) return Connection.Expired;
        return await authority.IsActiveAsync(grant.Token, ct) ? Connection.Connected : Connection.Revoked;
    }

    public async Task LogoutAsync(CancellationToken ct)
    {
        if (vault.State.Session is not { } grant) return;
        try { await authority.RevokeAsync(grant.Token, ct); }
        finally
        {
            vault.State.Session = null;
            vault.Save();
        }
    }
}
