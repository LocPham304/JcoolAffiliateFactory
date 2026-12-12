using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using T00;

namespace T01;

internal enum Network { Threads, Facebook }

internal interface ICredentialStore
{
    Grant? Read(Network service);
    void Write(Network service, Grant? secret);
}

internal sealed record Receipt(string Status, DateTimeOffset At, string? PostId = null);
internal sealed record Preview(string Text, string Digest, string Decision, DateTimeOffset At, Gallery? Media = null);

internal sealed class SocialState
{
    public Dictionary<Network, Grant> Grants { get; init; } = [];
    public Dictionary<string, Receipt> Attempts { get; init; } = [];
    public Preview? LastDryRun { get; set; }
}

// Separate from the T00 file. No access tokens in receipt keys or console output.
internal sealed class SocialStore(string directory) : ProtectedStore<SocialState>(directory), ICredentialStore
{
    public Grant? Read(Network service) => State.Grants.GetValueOrDefault(service);

    public void Write(Network service, Grant? secret)
    {
        if (secret == null) State.Grants.Remove(service);
        else State.Grants[service] = secret;
        Save();
    }

    private static string DigestOf(string text, Gallery? gallery)
    {
        var material = "Threads dry run\n" + text;
        if (gallery != null)
        {
            material += $"\n{gallery.Key}:{gallery.IsIllustration}";
            foreach (var file in gallery.Files)
            {
                using var stream = File.OpenRead(file);
                material += "\n" + Convert.ToHexString(SHA256.HashData(stream));
            }
        }
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(material)));
    }

    public Preview Stage(string text, Gallery? gallery = null)
    {
        var digest = DigestOf(text, gallery);
        if (State.LastDryRun?.Digest != digest)
            State.LastDryRun = new(text, digest, "PENDING", DateTimeOffset.UtcNow, gallery);
        Save();
        return State.LastDryRun;
    }

    public Preview Current()
    {
        var draft = State.LastDryRun ?? throw new InvalidOperationException();
        if (DigestOf(draft.Text, draft.Media) != draft.Digest)
            throw new InvalidDataException("Media changed. Regenerate and review again.");
        return draft;
    }

    public Preview Review(string decision)
    {
        var draft = Current();
        if (decision != "APPROVE " + draft.Digest && decision != "REJECT " + draft.Digest)
            throw new InvalidDataException();
        State.LastDryRun = draft with
        {
            Decision = decision.StartsWith("APPROVE ", StringComparison.Ordinal) ? "APPROVED-DRY-ONLY" : "REJECTED",
            At = DateTimeOffset.UtcNow
        };
        Save();
        return State.LastDryRun;
    }
}

internal sealed record Target(string Id, string Name);
internal sealed record Post(string Text, Uri? Link = null);
internal interface ISocialPublisher
{
    Network Service { get; }
    Task<Target> AccountAsync(CancellationToken ct);
    Task<string> PublishAsync(Target target, Post post, CancellationToken ct);
}

// No CLI route to real publishing in T01. Only protocol tests exercise this boundary.
// A review of a dry run is never a live approval.
internal sealed class Publication(SocialStore store)
{
    public async Task<string> SendAsync(ISocialPublisher publisher, Post post,
        Func<Network, Target, Post, bool> confirmThisSend, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (string.IsNullOrWhiteSpace(post.Text) || post.Link is { } link && (!link.IsAbsoluteUri ||
            link.Scheme != "https" || link.UserInfo.Length != 0 || !link.IsDefaultPort || link.IsLoopback))
            throw new InvalidDataException();
        var target = await publisher.AccountAsync(ct);
        var normalized = Regex.Replace(post.Text.Normalize().Trim(), @"\s+", " ");
        var identity = $"{publisher.Service}\n{target.Id}\n{normalized}\n{post.Link?.AbsoluteUri}";
        var key = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(identity)));
        if (store.State.Attempts.ContainsKey(key))
            throw new InvalidOperationException("Duplicate or unresolved attempt.");
        if (!confirmThisSend(publisher.Service, target, post)) throw new OperationCanceledException();
        ct.ThrowIfCancellationRequested();
        store.State.Attempts.Add(key, new("PENDING", DateTimeOffset.UtcNow));
        store.Save();
        try
        {
            var id = await publisher.PublishAsync(target, post, ct);
            if (!Regex.IsMatch(id, @"\A[0-9]+(?:_[0-9]+)?\z")) throw new InvalidDataException();
            store.State.Attempts[key] = new("PUBLISHED", DateTimeOffset.UtcNow, id);
            store.Save();
            return id;
        }
        catch
        {
            // Failure after dispatch can mean the remote system accepted the request.
            store.State.Attempts[key] = new("NEEDS-RECONCILIATION", DateTimeOffset.UtcNow);
            store.Save();
            throw;
        }
    }
}
