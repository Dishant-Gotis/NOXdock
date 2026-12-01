using System.Text.RegularExpressions;
using Microsoft.Extensions.Logging;
using NOXdock.Infrastructure.Persistence;

namespace NOXdock.Infrastructure.Logging;

/// <summary>
/// Bounded local file logger that redacts URLs with query strings and credential/token patterns.
/// </summary>
public sealed partial class RedactingFileLoggerProvider(string? logPath = null) : ILoggerProvider
{
    private const long MaxLogBytes = 512 * 1024;
    private readonly string _logPath = logPath ?? Path.Combine(AtomicJsonFileStore.GetAppDataDirectory(), "logs", "noxdock.log");
    private readonly Lock _sync = new();

    public ILogger CreateLogger(string categoryName) => new RedactingFileLogger(this, categoryName);

    public void Dispose()
    {
    }

    internal void WriteLine(string category, LogLevel level, string message, Exception? exception)
    {
        string redacted = RedactSensitiveText(message);
        string line = $"{DateTimeOffset.Now:yyyy-MM-dd HH:mm:ss.fff} [{level}] {category}: {redacted}";
        if (exception is not null)
        {
            line += $"{Environment.NewLine}  {exception.GetType().Name}: {RedactSensitiveText(exception.Message)}";
        }

        lock (_sync)
        {
            try
            {
                string? dir = Path.GetDirectoryName(_logPath);
                if (!string.IsNullOrWhiteSpace(dir))
                {
                    Directory.CreateDirectory(dir);
                }

                if (File.Exists(_logPath) && new FileInfo(_logPath).Length > MaxLogBytes)
                {
                    string prevPath = $"{_logPath}.1";
                    File.Move(_logPath, prevPath, overwrite: true);
                }

                File.AppendAllText(_logPath, line + Environment.NewLine);
            }
            catch (Exception)
            {
            }
        }
    }

    public static string RedactSensitiveText(string? input)
    {
        if (string.IsNullOrEmpty(input))
        {
            return string.Empty;
        }

        string result = SecretPairRegex().Replace(input, "$1=[REDACTED]");
        return UrlQueryRegex().Replace(result, "$1?[REDACTED]");
    }

    [GeneratedRegex(@"(?i)\b(token|secret|password|apikey|api_key|bearer)\s*[:=]\s*\S+")]
    private static partial Regex SecretPairRegex();

    [GeneratedRegex(@"(https?://[^\s\?]+)\?[^\s]+")]
    private static partial Regex UrlQueryRegex();

    private sealed class RedactingFileLogger(RedactingFileLoggerProvider provider, string category) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => logLevel >= LogLevel.Information;

        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            if (!IsEnabled(logLevel))
            {
                return;
            }

            string message = formatter(state, exception);
            provider.WriteLine(category, logLevel, message, exception);
        }
    }
}
