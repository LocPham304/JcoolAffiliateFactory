using System.Security.Cryptography;
using System.Text.Json;
using AffiliateFactory.Core.Contracts;
using AffiliateFactory.Core.Enums;

namespace AffiliateFactory.Infrastructure.Security;

// Exclusive file lock + Windows DPAPI CurrentUser + atomic file replacement.
public class ProtectedStore<T> : IDisposable where T : class, new()
{
    private readonly string path;
    private readonly FileStream lease;

    public T State { get; }

    public ProtectedStore(string directory, string fileName = "state.dpapi")
    {
        Directory.CreateDirectory(directory);
        path = Path.Combine(directory, fileName);
        lease = new FileStream(path + ".lock", FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        try
        {
            if (!File.Exists(path))
            {
                State = new T();
                return;
            }

            var encrypted = File.ReadAllBytes(path);
            var clear = ProtectedData.Unprotect(encrypted, null, DataProtectionScope.CurrentUser);
            try
            {
                State = JsonSerializer.Deserialize<T>(clear) ?? throw new JsonException("Trạng thái giải mã rỗng.");
            }
            finally
            {
                CryptographicOperations.ZeroMemory(clear);
            }
        }
        catch
        {
            lease.Dispose();
            throw;
        }
    }

    public void Save()
    {
        var clear = JsonSerializer.SerializeToUtf8Bytes(State);
        byte[] cipher;
        try
        {
            cipher = ProtectedData.Protect(clear, null, DataProtectionScope.CurrentUser);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(clear);
        }

        var temp = path + ".tmp";
        File.WriteAllBytes(temp, cipher);
        File.Move(temp, path, overwrite: true);
    }

    public void Dispose()
    {
        lease.Dispose();
        GC.SuppressFinalize(this);
    }
}

public sealed class CredentialVaultData
{
    public Dictionary<string, string> Secrets { get; init; } = new(StringComparer.Ordinal);
    public Dictionary<SocialChannel, SocialGrant> Grants { get; init; } = [];
}

// Never auto-migrates exposed T00/T01 prototype keys. Corrupted stores fail safely without leaking plaintext.
public sealed class DpapiCredentialStore(string directory) : ICredentialStore
{
    private const string VaultFileName = "credentials.dpapi";
    private readonly Lock sync = new();

    public string VaultFilePath => Path.Combine(directory, VaultFileName);

    public string? ReadSecret(string key)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        lock (sync)
        {
            try
            {
                using var store = new ProtectedStore<CredentialVaultData>(directory, VaultFileName);
                return store.State.Secrets.TryGetValue(key, out var value) && !string.IsNullOrWhiteSpace(value)
                    ? value
                    : null;
            }
            catch (Exception ex) when (ex is CryptographicException or JsonException or InvalidDataException)
            {
                return null;
            }
        }
    }

    public void WriteSecret(string key, string secret)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        if (string.IsNullOrWhiteSpace(secret) || secret.Any(char.IsControl) || secret.Any(char.IsWhiteSpace))
            throw new InvalidDataException("Giá trị bí mật không hợp lệ.");

        lock (sync)
        {
            using var store = OpenOrResetCorrupted();
            store.State.Secrets[key] = secret;
            store.Save();
        }
    }

    public void RemoveSecret(string key)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        lock (sync)
        {
            if (!File.Exists(VaultFilePath)) return;
            using var store = OpenOrResetCorrupted();
            if (store.State.Secrets.Remove(key))
                store.Save();
        }
    }

    public bool HasSecret(string key) => ReadSecret(key) != null;

    public SocialGrant? ReadGrant(SocialChannel service)
    {
        lock (sync)
        {
            try
            {
                using var store = new ProtectedStore<CredentialVaultData>(directory, VaultFileName);
                return store.State.Grants.TryGetValue(service, out var grant) && !string.IsNullOrWhiteSpace(grant.Token)
                    ? new SocialGrant { Token = grant.Token, ExpiresUtc = grant.ExpiresUtc, VerifiedPageId = grant.VerifiedPageId, LongLivedSinceUtc = grant.LongLivedSinceUtc }
                    : null;
            }
            catch (Exception ex) when (ex is CryptographicException or JsonException or InvalidDataException)
            {
                return null;
            }
        }
    }

    public void WriteGrant(SocialChannel service, SocialGrant? grant)
    {
        lock (sync)
        {
            using var store = OpenOrResetCorrupted();
            if (grant == null)
            {
                store.State.Grants.Remove(service);
            }
            else
            {
                if (string.IsNullOrWhiteSpace(grant.Token))
                    throw new InvalidDataException("Token OAuth không hợp lệ.");
                store.State.Grants[service] = new SocialGrant
                {
                    Token = grant.Token,
                    ExpiresUtc = grant.ExpiresUtc, VerifiedPageId = grant.VerifiedPageId, LongLivedSinceUtc = grant.LongLivedSinceUtc
                };
            }
            store.Save();
        }
    }

    private ProtectedStore<CredentialVaultData> OpenOrResetCorrupted()
    {
        try
        {
            return new ProtectedStore<CredentialVaultData>(directory, VaultFileName);
        }
        catch (Exception ex) when (ex is CryptographicException or JsonException)
        {
            if (File.Exists(VaultFilePath))
                File.Delete(VaultFilePath);
            return new ProtectedStore<CredentialVaultData>(directory, VaultFileName);
        }
    }
}

public sealed class DpapiAiStateStore(string directory) : IAiStateStore
{
    private const string FileName = "ai-state.dpapi";
    private readonly Lock sync = new();

    public AiProviderState ReadState()
    {
        lock (sync)
        {
            try
            {
                using var store = new ProtectedStore<AiProviderState>(directory, FileName);
                return store.State;
            }
            catch (Exception ex) when (ex is CryptographicException or JsonException)
            {
                return new AiProviderState();
            }
        }
    }

    public void SaveState(AiProviderState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        lock (sync)
        {
            var filePath = Path.Combine(directory, FileName);
            ProtectedStore<AiProviderState> store;
            try
            {
                store = new ProtectedStore<AiProviderState>(directory, FileName);
            }
            catch (Exception ex) when (ex is CryptographicException or JsonException)
            {
                if (File.Exists(filePath))
                    File.Delete(filePath);
                store = new ProtectedStore<AiProviderState>(directory, FileName);
            }

            using (store)
            {
                store.State.Model = state.Model;
                store.State.Cache = state.Cache;
                store.State.CacheEntries = state.CacheEntries ?? new(StringComparer.Ordinal);
                store.State.Usage = state.Usage;
                store.State.Window = state.Window;
                store.State.RetryAtUtc = state.RetryAtUtc;
                store.Save();
            }
        }
    }
}
