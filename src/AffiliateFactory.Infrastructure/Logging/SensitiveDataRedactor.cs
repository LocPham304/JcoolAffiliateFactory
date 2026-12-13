using System.Text.RegularExpressions;
using AffiliateFactory.Core.Contracts;
using Serilog;
using Serilog.Core;
using Serilog.Events;
using Serilog.Formatting;
using Serilog.Formatting.Display;

namespace AffiliateFactory.Infrastructure.Logging;

public sealed partial class SensitiveDataRedactor : ISensitiveDataRedactor
{
    private const string Redacted = "[REDACTED]";

    public string Redact(string? input)
    {
        if (string.IsNullOrEmpty(input))
            return string.Empty;

        var result = OAuthUriPattern().Replace(input, Redacted);
        result = GoogleApiKeyPattern().Replace(result, Redacted);
        result = MetaTokenPattern().Replace(result, Redacted);
        result = BearerHeaderPattern().Replace(result, "$1" + Redacted);
        result = KeyValueSecretPattern().Replace(result, "$1$2" + Redacted);
        result = CookieHeaderPattern().Replace(result, "$1" + Redacted);
        return result;
    }

    [GeneratedRegex(@"https://[^\s?""']+\?(?=[^\s""']*\b(?:code|state|error|access_token)=)[^\s""']+", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex OAuthUriPattern();

    [GeneratedRegex(@"AIza[0-9A-Za-z_\-]{20,}", RegexOptions.CultureInvariant)]
    private static partial Regex GoogleApiKeyPattern();

    [GeneratedRegex(@"\b(?:EA[A-Za-z0-9]{20,}|TH[A-Za-z0-9_.-]{20,})\b", RegexOptions.CultureInvariant)]
    private static partial Regex MetaTokenPattern();

    [GeneratedRegex(@"(Authorization\s*[:=]\s*Bearer\s+|Bearer\s+)([A-Za-z0-9\-._~+/]+=*)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex BearerHeaderPattern();

    [GeneratedRegex(@"\b(x-goog-api-key|api[_-]?key|access[_-]?token|refresh[_-]?token|client[_-]?secret|app[_-]?secret|password|passwd|secret|code|code_verifier|state)([""']?\s*[:=]\s*[""']?)([^\s&""',;}{]+)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex KeyValueSecretPattern();

    [GeneratedRegex(@"\b(Cookie|Set-Cookie)(\s*[:=]\s*)([^\r\n]+)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex CookieHeaderPattern();
}

public sealed class RedactingTextFormatter(ISensitiveDataRedactor redactor, string outputTemplate) : ITextFormatter
{
    private readonly MessageTemplateTextFormatter inner = new(outputTemplate);

    public void Format(LogEvent logEvent, TextWriter output)
    {
        using var buffer = new StringWriter();
        inner.Format(logEvent, buffer);
        output.Write(redactor.Redact(buffer.ToString()));
    }
}

public static class LoggingSetup
{
    private const string OutputTemplate =
        "{Timestamp:yyyy-MM-dd HH:mm:ss.fff zzz} [{Level:u3}] [Event:{EventId}] [Corr:{CorrelationId}] {SourceContext} {Message:lj}{NewLine}{Exception}";

    public static Logger CreateLogger(string logDirectory, ISensitiveDataRedactor redactor)
    {
        Directory.CreateDirectory(logDirectory);
        var formatter = new RedactingTextFormatter(redactor, OutputTemplate);
        var logPath = Path.Combine(logDirectory, "app-.log");

        return new LoggerConfiguration()
            .MinimumLevel.Information()
            .Enrich.FromLogContext()
            .WriteTo.File(
                formatter: formatter,
                path: logPath,
                rollingInterval: RollingInterval.Day,
                retainedFileCountLimit: 14,
                fileSizeLimitBytes: 10 * 1024 * 1024,
                rollOnFileSizeLimit: true,
                shared: false)
            .WriteTo.Debug(formatter: formatter)
            .CreateLogger();
    }
}
