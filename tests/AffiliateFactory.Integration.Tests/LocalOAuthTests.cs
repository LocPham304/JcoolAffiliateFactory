using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using AffiliateFactory.Core.Contracts;
using AffiliateFactory.Core.Enums;
using AffiliateFactory.Infrastructure.Configuration;
using AffiliateFactory.Infrastructure.Logging;
using AffiliateFactory.Infrastructure.Providers;
using AffiliateFactory.Infrastructure.Security;
using Xunit;

namespace AffiliateFactory.Integration.Tests;

public sealed class LocalOAuthTests : IDisposable
{
    private const string Host = "threads-sample.meta";
    private readonly DirectoryInfo dir = Directory.CreateTempSubdirectory("jcool-oauth-");
    private readonly LocalHttpsListener listener = new();
    private readonly X509Certificate2 certificate;
    private readonly OAuthCallbackSession session;
    private readonly CancellationTokenSource stop = new(TimeSpan.FromSeconds(15));

    public LocalOAuthTests()
    {
        using var reservation = new TcpListener(IPAddress.Loopback, 0);
        reservation.Start();
        var port = ((IPEndPoint)reservation.LocalEndpoint).Port;
        session = new(new Uri($"https://{Host}:{port}/callback"), Guid.NewGuid().ToString("N"), DateTimeOffset.UtcNow.AddMinutes(1));
        certificate = Issue(DateTimeOffset.UtcNow.AddDays(1));
    }

    private static X509Certificate2 Issue(DateTimeOffset until)
    {
        using var key = RSA.Create(2048);
        var csr = new CertificateRequest("CN=" + Host, key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        SubjectAlternativeNameBuilder san = new();
        san.AddDnsName(Host);
        csr.CertificateExtensions.Add(san.Build());
        using var pem = csr.CreateSelfSigned(until.AddDays(-2), until);
        return X509CertificateLoader.LoadPkcs12(pem.Export(X509ContentType.Pkcs12), null, X509KeyStorageFlags.UserKeySet);
    }

    // Trust only the test certificate for this client. The OS trust store is never modified.
    private X509ChainPolicy Policy() => new()
    {
        TrustMode = X509ChainTrustMode.CustomRootTrust,
        CustomTrustStore = { certificate },
        DisableCertificateDownloads = true,
        RevocationMode = X509RevocationMode.Offline
    };

    private async Task<string> Get(string target, string method = "GET", string? host = null, string extra = "")
    {
        using TcpClient client = new();
        await client.ConnectAsync(IPAddress.Loopback, session.Redirect.Port, stop.Token);
        using var ssl = new SslStream(client.GetStream());
        await ssl.AuthenticateAsClientAsync(new SslClientAuthenticationOptions
        {
            TargetHost = Host, CertificateChainPolicy = Policy()
        }, stop.Token);
        var request = $"{method} {target} HTTP/1.1\r\nHost: {host ?? session.Redirect.Authority}\r\n{extra}\r\n";
        await ssl.WriteAsync(Encoding.ASCII.GetBytes(request), stop.Token);
        using var reader = new StreamReader(ssl, Encoding.UTF8);
        return await reader.ReadToEndAsync(stop.Token);
    }

    private Task<OAuthCallbackResult> Start() => listener.ReceiveAsync(session, certificate, () => { }, stop.Token);

    private void AssertReleased()
    {
        using var probe = new TcpListener(IPAddress.Loopback, session.Redirect.Port) { ExclusiveAddressUse = true };
        probe.Start();
    }

    [Fact]
    public void HostsAndCertificateChecksRejectConflictsAndMissingKeys()
    {
        Assert.True(LocalOAuthEnvironmentValidator.HasMapping(["127.0.0.1  test  THREADS-SAMPLE.META # note"], Host));
        Assert.False(LocalOAuthEnvironmentValidator.HasMapping(["# 127.0.0.1 threads-sample.meta"], Host));
        Assert.False(LocalOAuthEnvironmentValidator.HasMapping(["127.0.0.1 threads-sample.meta","::1 threads-sample.meta"], Host));
        var provider = new LocalCertificateProvider(StoragePaths.CreateForDirectory(dir.FullName));
        Assert.False(provider.HasMkcert());
        Assert.Throws<LocalOAuthException>(() => provider.Open(Host));
        using var chain = new X509Chain { ChainPolicy = Policy() };
        LocalCertificateProvider.Validate(certificate, Host, chain);
        Assert.Throws<LocalOAuthException>(() => LocalCertificateProvider.Validate(certificate, "wrong.test", chain));
        using var expired = Issue(DateTimeOffset.UtcNow.AddDays(-1));
        Assert.Throws<LocalOAuthException>(() => LocalCertificateProvider.Validate(expired, Host, chain));
        using var pub = X509CertificateLoader.LoadCertificate(certificate.RawData);
        Assert.Throws<LocalOAuthException>(() => LocalCertificateProvider.Validate(pub, Host, chain));
        using var unknown = Issue(DateTimeOffset.UtcNow.AddDays(1));
        Assert.Throws<LocalOAuthException>(() => LocalCertificateProvider.Validate(unknown, Host, chain));
    }

    [Fact]
    public async Task RealTlsRejectsBadRequestsThenAcceptsOnlyOneCallback()
    {
        var task = Start();
        var path = $"/callback?code=sample-value&state={session.State}";
        Assert.Contains("400 Bad Request", await Get(path, "POST"));
        Assert.Contains("400 Bad Request", await Get(path, host: "other.test"));
        Assert.Contains("400 Bad Request", await Get(path, extra: "Host: example.test\r\n"));
        Assert.Contains("400 Bad Request", await Get(path.Replace("/callback", "/wrong")));
        Assert.Contains("400 Bad Request", await Get(path.Replace(session.State, "wrong")));
        Assert.Contains("400 Bad Request", await Get(path + "&code=other"));
        Assert.Contains("400 Bad Request", await Get(path + new string('a', 8500)));
        var page = await Get(path);
        Assert.Contains("200 OK", page);
        Assert.Contains("Đã nhận phản hồi", page);
        Assert.Contains("Cache-Control: no-store", page);
        Assert.Contains("Referrer-Policy: no-referrer", page);
        Assert.Contains("default-src 'none'", page);
        Assert.DoesNotContain(session.State, page);
        Assert.DoesNotContain("sample-value", page);
        var result = await task;
        Assert.False(result.Denied);
        Assert.DoesNotContain(session.State, result.ToString());
        Assert.DoesNotContain(session.State, session.ToString());
        Assert.DoesNotContain("callback?", new SensitiveDataRedactor().Redact(result.Callback));
        AssertReleased();
        var next = listener.ReceiveAsync(session with { State = "next" }, certificate, () => { }, stop.Token);
        Assert.Contains("400 Bad Request", await Get(path));
        Assert.Contains("200 OK", await Get("/callback?state=next&error=access_denied"));
        Assert.True((await next).Denied);
        AssertReleased();
    }

    [Fact]
    public async Task ConflictCancellationAndConcurrentStartNeverReplaceListener()
    {
        using (var taken = new TcpListener(IPAddress.Loopback, session.Redirect.Port))
        {
            taken.Start();
            await Assert.ThrowsAsync<LocalOAuthException>(Start);
            Assert.True(taken.Server.IsBound);
        }
        var pending = Start();
        await Assert.ThrowsAsync<LocalOAuthException>(Start);
        stop.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => pending);
        AssertReleased();
    }

    [Fact]
    public async Task ExpiredSessionAndTimeoutClosePort()
    {
        foreach (var milliseconds in new[] { -1, 180 })
            await Assert.ThrowsAsync<LocalOAuthException>(() => listener.ReceiveAsync(
                session with { ExpiresUtc = DateTimeOffset.UtcNow.AddMilliseconds(milliseconds) },
                certificate, () => { }, stop.Token));
        AssertReleased();
    }

    [Fact]
    public async Task ManualCallbackFailureCannotPersistOrReplay()
    {
        var credentials = new DpapiCredentialStore(dir.FullName);
        using var provider = new ThreadsClient(credentials, new Rejected());
        var manual = provider.CreateAuthorizationSession("123", session.Redirect);
        var redirect = $"{manual.RedirectUri}?state={manual.State}&code=fixture#_";
        var rejection = await Assert.ThrowsAsync<MetaException>(() =>
            provider.CompleteAuthorizationAsync(manual, redirect, "fixture", default));
        Assert.Equal(MetaIssue.InvalidContent, rejection.Issue);
        Assert.Null(credentials.ReadGrant(SocialChannel.Threads));
        var replay = await Assert.ThrowsAsync<MetaException>(() =>
            provider.CompleteAuthorizationAsync(manual, redirect, "fixture", default));
        Assert.Equal(MetaIssue.BadCallback, replay.Issue);
        var cancelled = provider.CreateAuthorizationSession("123", session.Redirect);
        provider.CancelAuthorization(cancelled);
        var invalid = await Assert.ThrowsAsync<MetaException>(() => provider.CompleteAuthorizationAsync(cancelled,
            $"{cancelled.RedirectUri}?state={cancelled.State}&code=fixture", "fixture", default));
        Assert.Equal(MetaIssue.BadCallback, invalid.Issue);
    }

    private sealed class Rejected : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.BadRequest)
            {
                Content = new StringContent("""{"error":{"code":100,"message":"mock failure"}}""")
            });
    }

    public void Dispose()
    {
        stop.Cancel();
        stop.Dispose();
        certificate.Dispose();
        dir.Delete(true);
    }
}
