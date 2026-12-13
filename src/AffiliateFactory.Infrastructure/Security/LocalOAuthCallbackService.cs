using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Web;
using AffiliateFactory.Core.Contracts;

namespace AffiliateFactory.Infrastructure.Security;

public sealed class LocalOAuthCallbackService(LocalOAuthEnvironmentValidator validator, LocalCertificateProvider certificates)
    : ILocalOAuthCallbackService
{
    private readonly LocalHttpsListener listener = new();

    public LocalOAuthReadiness Inspect(Uri redirect) => validator.Inspect(redirect);

    public async Task<OAuthCallbackResult> ReceiveAsync(OAuthCallbackSession session, Action onListening, CancellationToken ct)
    {
        var status = Inspect(session.Redirect);
        if (!status.Ready) throw new LocalOAuthException(status.Guidance);
        using var certificate = certificates.Open(session.Redirect.Host);
        return await listener.ReceiveAsync(session, certificate, onListening, ct);
    }
}

// A single HTTP/1.1 GET per TLS connection. No HTTP access log, cookies, forwarding or static file server.
public sealed class LocalHttpsListener
{
    private int busy;
    private const int MaxHeader = 16384;
    private const string Received = "Đã nhận phản hồi xác thực. Vui lòng quay lại Jcool Affiliate Factory để kiểm tra kết quả kết nối.";
    private const string Invalid = "Phản hồi không hợp lệ. Hãy quay lại Jcool Affiliate Factory.";
    private const string TimedOut = "Phiên OAuth hết hạn. Hãy kết nối lại.";

    public async Task<OAuthCallbackResult> ReceiveAsync(OAuthCallbackSession session, X509Certificate2 certificate,
        Action onListening, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var remaining = session.ExpiresUtc - DateTimeOffset.UtcNow;
        if (remaining <= TimeSpan.Zero) throw new LocalOAuthException(TimedOut);
        if (session.Redirect.Scheme != "https" || string.IsNullOrEmpty(session.State) ||
            session.Redirect.Query != "" || session.Redirect.Fragment != "" || session.Redirect.UserInfo != "")
            throw new LocalOAuthException("Cấu hình callback không hợp lệ.");
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(remaining);
        using var socket = new TcpListener(IPAddress.Loopback, session.Redirect.Port) { ExclusiveAddressUse = true };
        if (Interlocked.Exchange(ref busy, 1) != 0) throw new LocalOAuthException("Đã có phiên OAuth đang chờ.");
        try
        {
            try { socket.Start(8); }
            catch (SocketException) { throw new LocalOAuthException($"Không mở được cổng {session.Redirect.Port}. Kiểm tra xung đột hoặc quyền truy cập."); }

            var result = new TaskCompletionSource<OAuthCallbackResult>(TaskCreationOptions.RunContinuationsAsynchronously);
            int claimed = 0;
            async Task Worker()
            {
                while (!timeout.IsCancellationRequested && !result.Task.IsCompleted)
                {
                    using var client = await socket.AcceptTcpClientAsync(timeout.Token).ConfigureAwait(false);
                    using var request = CancellationTokenSource.CreateLinkedTokenSource(timeout.Token);
                    request.CancelAfter(TimeSpan.FromSeconds(5));
                    try
                    {
                        using var stream = new SslStream(client.GetStream());
                        await stream.AuthenticateAsServerAsync(new SslServerAuthenticationOptions
                        {
                            ServerCertificate = certificate,
                            EnabledSslProtocols = SslProtocols.Tls12 | SslProtocols.Tls13,
                            ApplicationProtocols = [SslApplicationProtocol.Http11]
                        }, request.Token).ConfigureAwait(false);
                        var header = await ReadHeaderAsync(stream, request.Token).ConfigureAwait(false);
                        var callback = Parse(header, session);
                        if (callback == null || Interlocked.CompareExchange(ref claimed, 1, 0) != 0)
                        {
                            await RespondAsync(stream, false, request.Token).ConfigureAwait(false);
                            continue;
                        }
                        try { await RespondAsync(stream, true, request.Token).ConfigureAwait(false); }
                        finally { result.TrySetResult(callback); }
                    }
                    catch (Exception ex) when (ex is IOException or AuthenticationException or OperationCanceledException
                        or SocketException or ArgumentException or FormatException) { /* Drop invalid or idle clients. */ }
                }
            }

            // A browser may preconnect without sending HTTP. Bound the number of simultaneous TLS handshakes.
            var workers = Enumerable.Range(0, 4).Select(_ => Worker()).ToArray();
            try
            {
                onListening();
                await Task.WhenAny(workers.Append(result.Task)).WaitAsync(timeout.Token);
                timeout.Token.ThrowIfCancellationRequested();
                if (!result.Task.IsCompleted) throw new LocalOAuthException("Đã dừng máy chủ callback. Hãy kết nối lại.");
                return await result.Task;
            }
            finally
            {
                timeout.Cancel();
                socket.Stop();
                try { await Task.WhenAll(workers); }
                catch (Exception ex) when (ex is OperationCanceledException or ObjectDisposedException or SocketException) { }
            }
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested) { throw new LocalOAuthException(TimedOut); }
        finally { socket.Stop(); Volatile.Write(ref busy, 0); }
    }

    private static async Task<string> ReadHeaderAsync(SslStream stream, CancellationToken ct)
    {
        byte[] buffer = new byte[MaxHeader];
        int size = 0;
        while (size < buffer.Length)
        {
            int read = await stream.ReadAsync(buffer.AsMemory(size), ct).ConfigureAwait(false);
            if (read == 0) break;
            size += read;
            int end = buffer.AsSpan(0, size).IndexOf("\r\n\r\n"u8);
            if (end >= 0)
                return end + 4 == size && buffer.AsSpan(0, size).IndexOfAnyInRange((byte)128, byte.MaxValue) < 0
                    ? Encoding.ASCII.GetString(buffer, 0, end) : "";
        }
        return "";
    }

    private static OAuthCallbackResult? Parse(string header, OAuthCallbackSession session)
    {
        var lines = header.Split("\r\n");
        if (lines.Length is < 2 or > 80 || lines[0].Split(' ') is not ["GET", var target, "HTTP/1.1"] ||
            target.Length > 8192 || !target.StartsWith(session.Redirect.AbsolutePath + "?", StringComparison.Ordinal) ||
            target.Contains('#') || target.Any(char.IsControl)) return null;

        bool hostSeen = false;
        foreach (var line in lines.Skip(1))
        {
            int colon = line.IndexOf(':');
            if (colon < 1 || line.Any(char.IsControl) || line[..colon].Any(char.IsWhiteSpace)) return null;
            var name = line[..colon].ToLowerInvariant();
            if (name is "transfer-encoding" or "content-length" or "upgrade") return null;
            if (name != "host") continue;
            if (hostSeen || !line[(colon + 1)..].Trim().Equals(session.Redirect.Authority, StringComparison.OrdinalIgnoreCase))
                return null;
            hostSeen = true;
        }
        if (!hostSeen || DateTimeOffset.UtcNow >= session.ExpiresUtc) return null;
        var suffix = target[session.Redirect.AbsolutePath.Length..];
        var query = HttpUtility.ParseQueryString(suffix);
        if (query.GetValues("state") is not [var state] || state != session.State) return null;
        if (query.GetValues("error") is [var error] && !string.IsNullOrWhiteSpace(error) && query["code"] == null)
            return new(null, true);
        if (query["error"] != null || query.GetValues("code") is not [var code] ||
            string.IsNullOrWhiteSpace(code) || code.Any(char.IsControl)) return null;
        return new(session.Redirect.AbsoluteUri + suffix, false);
    }

    private static async Task RespondAsync(SslStream stream, bool valid, CancellationToken ct)
    {
        var html = "<!doctype html><html lang=vi><meta charset=utf-8><title>Jcool Affiliate Factory</title><p>" +
            (valid ? Received : Invalid) + "</p></html>";
        var status = valid ? "200 OK" : "400 Bad Request";
        var headers = $"HTTP/1.1 {status}\r\nContent-Type: text/html; charset=utf-8\r\n" +
            $"Content-Length: {Encoding.UTF8.GetByteCount(html)}\r\nCache-Control: no-store\r\nReferrer-Policy: no-referrer\r\n" +
            "Content-Security-Policy: default-src 'none'; base-uri 'none'; frame-ancestors 'none'; form-action 'none'\r\n" +
            "X-Content-Type-Options: nosniff\r\nConnection: close\r\n\r\n";
        await stream.WriteAsync(Encoding.UTF8.GetBytes(headers + html), ct).ConfigureAwait(false);
    }
}
