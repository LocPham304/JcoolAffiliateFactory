using System.Security.Cryptography;
using System.Text.Json;

namespace T00;

// Exclusive access covers the whole CLI operation, including retries and atomic replacement.
internal sealed class Vault(string directory) : ProtectedStore<LocalState>(directory);

internal class ProtectedStore<T> : IDisposable where T : class, new()
{
    private readonly string path;
    private readonly FileStream lease;
    public T State { get; }

    public ProtectedStore(string directory)
    {
        Directory.CreateDirectory(directory);
        path = Path.Combine(directory, "state.dpapi");
        lease = File.Open(path + ".lock", FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        try
        {
            if (!File.Exists(path))
            {
                State = new();
                return;
            }
            var clear = ProtectedData.Unprotect(File.ReadAllBytes(path), null, DataProtectionScope.CurrentUser);
            try { State = JsonSerializer.Deserialize<T>(clear) ?? throw new JsonException(); }
            finally { CryptographicOperations.ZeroMemory(clear); }
        }
        catch { lease.Dispose(); throw; }
    }

    public void Save()
    {
        var clear = JsonSerializer.SerializeToUtf8Bytes(State);
        try
        {
            var cipher = ProtectedData.Protect(clear, null, DataProtectionScope.CurrentUser);
            File.WriteAllBytes(path + ".new", cipher);
            File.Move(path + ".new", path, true);
        }
        finally { CryptographicOperations.ZeroMemory(clear); }
    }

    public void Dispose() => lease.Dispose();
}

internal sealed record Limits(int Rpm, int Tpm, int Rpd, int DailyCalls, int DailyTokens)
{
    public void Validate()
    {
        if (Rpm <= 0 || Tpm <= 0 || Rpd <= 0 || DailyCalls <= 0 || DailyCalls > Rpd || DailyTokens <= 0)
            throw new AiError("Require positive Free Tier limits and a local daily call cap <= RPD.");
    }
}

internal sealed record Selection(string Id, Limits Limits, DateOnly VerifiedOn);
internal sealed record Cached(string Hash, JsonElement Result, DateTimeOffset Until);
internal sealed record Attempt(DateTimeOffset At, int Input);

internal sealed class Daily
{
    public DateOnly Date { get; init; }
    public int Requests { get; set; }
    public int Generations { get; set; }
    public long Input { get; set; }
    public long Output { get; set; }
    public long Thoughts { get; set; }
    public long Total { get; set; }
    public long Reserved { get; set; }
    public int Hits { get; set; }
    public bool Exhausted { get; set; }
}

internal sealed class LocalState
{
    private static readonly TimeZoneInfo Pacific = TimeZoneInfo.FindSystemTimeZoneById("Pacific Standard Time");
    public string? ApiKey { get; set; }
    public Grant? Session { get; set; }
    public Selection? Model { get; set; }
    public Cached? Cache { get; set; }
    public Daily Usage { get; set; } = new();
    public List<Attempt> Window { get; init; } = [];
    public DateTimeOffset? RetryAt { get; set; }

    public void SetKey(string? value)
    {
        ApiKey = value;
        Model = null;
        Cache = null;
        // Rotating a key does not restore a project's quota.
    }

    public Daily Today(DateTimeOffset now)
    {
        var date = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(now, Pacific).DateTime);
        if (Usage.Date < date) Usage = new() { Date = date };
        if (Usage.Date > date) throw new AiError("Check system time before resuming.");
        Window.RemoveAll(x => x.At <= now.AddMinutes(-1));
        if (Cache?.Until <= now) Cache = null;
        if (RetryAt <= now) RetryAt = null;
        return Usage;
    }
}

internal sealed class AiError(string message) : Exception(message);
