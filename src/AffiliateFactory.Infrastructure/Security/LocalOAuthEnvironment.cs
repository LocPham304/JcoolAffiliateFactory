using System.Net;
using System.Net.NetworkInformation;
using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Security.Principal;
using AffiliateFactory.Core.Contracts;
using AffiliateFactory.Infrastructure.Configuration;

namespace AffiliateFactory.Infrastructure.Security;

public sealed class LocalCertificateProvider(StoragePaths paths)
{
    public string DirectoryPath => Path.Combine(paths.BaseDirectory, "oauth-https");
    public const string MkcertHash = "D2660B50A9ED59EADA480750561C96ABC2ED4C9A38C6A24D93E30E0977631398";

    public bool HasMkcert()
    {
        try
        {
            using var input = File.OpenRead(Path.Combine(DirectoryPath, "mkcert.exe"));
            return Convert.ToHexString(SHA256.HashData(input)) == MkcertHash;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return false; }
    }

    private static bool PrivateFile(string path)
    {
        var file = new FileInfo(path);
        if (!file.Exists || file.Attributes.HasFlag(FileAttributes.ReparsePoint)) return false;
        using var identity = WindowsIdentity.GetCurrent();
        var rules = file.GetAccessControl().GetAccessRules(true, true, typeof(SecurityIdentifier));
        return rules.Cast<FileSystemAccessRule>().All(rule => rule.AccessControlType != AccessControlType.Allow ||
            rule.IdentityReference.Equals(identity.User) || rule.IdentityReference.Value is "S-1-5-18" or "S-1-5-32-544");
    }

    public X509Certificate2 Open(string host)
    {
        var key = Path.Combine(DirectoryPath, "server-key.pem");
        if (!PrivateFile(key)) throw new LocalOAuthException("Thiếu khóa riêng hoặc quyền đọc quá rộng. Kiểm tra thư mục oauth-https.");
        try
        {
            using var pem = X509Certificate2.CreateFromPemFile(Path.Combine(DirectoryPath, "server.pem"), key);
            using var ca = X509CertificateLoader.LoadCertificateFromFile(Path.Combine(DirectoryPath, "ca", "rootCA.pem"));
            using var roots = new X509Store(StoreName.Root, StoreLocation.CurrentUser);
            roots.Open(OpenFlags.ReadOnly);
            if (!roots.Certificates.Contains(ca))
                throw new LocalOAuthException("CA riêng của Jcool chưa được tin cậy. Kiểm tra bước Trust trong hướng dẫn.");
            using var chain = new X509Chain();
            // mkcert issues directly from a private root without a CRL. Limit this offline
            // preflight to that single trusted issuer. No system or TLS client policy is changed.
            chain.ChainPolicy.TrustMode = X509ChainTrustMode.CustomRootTrust;
            chain.ChainPolicy.CustomTrustStore.Add(ca);
            chain.ChainPolicy.VerificationFlags = X509VerificationFlags.IgnoreEndRevocationUnknown;
            chain.ChainPolicy.DisableCertificateDownloads = true;
            chain.ChainPolicy.RevocationMode = X509RevocationMode.Offline;
            chain.ChainPolicy.ApplicationPolicy.Add(new Oid("1.3.6.1.5.5.7.3.1"));
            Validate(pem, host, chain);
            if (chain.ChainElements.Count != 2 || !chain.ChainElements[1].Certificate.Equals(ca))
                throw new LocalOAuthException("Chứng chỉ không thuộc CA riêng của Jcool.");
            // Schannel needs a user key container. The temporary key is removed when the listener disposes it.
            var bytes = pem.Export(X509ContentType.Pkcs12);
            try { return X509CertificateLoader.LoadPkcs12(bytes, null, X509KeyStorageFlags.UserKeySet); }
            finally { CryptographicOperations.ZeroMemory(bytes); }
        }
        catch (Exception ex) when (ex is CryptographicException or IOException or UnauthorizedAccessException or ArgumentException)
        {
            throw new LocalOAuthException("Không đọc được cặp chứng chỉ và khóa HTTPS. Kiểm tra hoặc cấp lại bằng mkcert.");
        }
    }

    public static void Validate(X509Certificate2 cert, string host, X509Chain chain)
    {
        if (!cert.HasPrivateKey || !cert.MatchesHostname(host, allowWildcards: false, allowCommonName: false))
            throw new LocalOAuthException("Chứng chỉ thiếu khóa riêng hoặc sai tên máy.");
        if (DateTime.Now < cert.NotBefore || DateTime.Now >= cert.NotAfter)
            throw new LocalOAuthException("Chứng chỉ ngoài thời hạn. Kiểm tra đồng hồ và cấp lại.");
        if (!chain.Build(cert))
            throw new LocalOAuthException("Windows chưa xác minh được chuỗi chứng chỉ. Kiểm tra CA trong CurrentUser.");
    }
}

public sealed class LocalOAuthEnvironmentValidator(LocalCertificateProvider provider)
{
    public static bool HasMapping(IEnumerable<string> lines, string host)
    {
        var matches = lines.Select(l => l.Split('#')[0].Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
            .Where(parts => parts.Skip(1).Any(name => name.TrimEnd('.').Equals(host, StringComparison.OrdinalIgnoreCase)))
            .ToList();
        return matches.Count > 0 && matches.All(parts => parts[0] == "127.0.0.1");
    }

    public static bool ResolvesLocally(string host)
    {
        try
        {
            var path = Path.Combine(Environment.SystemDirectory, "drivers", "etc", "hosts");
            if (!HasMapping(File.ReadLines(path), host)) return false;
            var addresses = Dns.GetHostAddresses(host);
            return addresses.Length > 0 && addresses.All(IPAddress.Loopback.Equals);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Net.Sockets.SocketException)
        { return false; }
    }

    public LocalOAuthReadiness Inspect(Uri redirect)
    {
        var hosts = ResolvesLocally(redirect.Host);
        var free = !IPGlobalProperties.GetIPGlobalProperties().GetActiveTcpListeners().Any(x => x.Port == redirect.Port);
        var mkcert = provider.HasMkcert();
        string? error = null;
        try { using var cert = provider.Open(redirect.Host); }
        catch (LocalOAuthException ex) { error = ex.Message; }
        return new(hosts, free, mkcert, error == null,
            !hosts ? $"Kiểm tra hosts và DNS. Chỉ ánh xạ {redirect.Host} về 127.0.0.1." :
            !free ? $"Cổng {redirect.Port} đang được dùng. Kiểm tra ứng dụng đang giữ cổng." :
            error ?? "HTTPS cục bộ sẵn sàng. Chỉ mở cổng khi bạn kết nối.");
    }
}
