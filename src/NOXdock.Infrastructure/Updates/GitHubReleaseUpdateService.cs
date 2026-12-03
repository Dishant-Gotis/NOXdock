using System.Diagnostics;
using System.Net.Http.Headers;
using System.Text.Json;
using NOXdock.Core.Updates;
using NOXdock.Infrastructure.Persistence;

namespace NOXdock.Infrastructure.Updates;

/// <summary>
/// Checks GitHub Releases for newer NOXdock versions, downloads the setup executable
/// over HTTPS, and launches it with <c>--update</c> for seamless in-place upgrade.
/// </summary>
public sealed class GitHubReleaseUpdateService : IAppUpdateService, IDisposable
{
    private const string LatestReleaseApiUrl = "https://api.github.com/repos/Dishant-Gotis/NOXdock/releases/latest";
    private readonly HttpClient _httpClient;

    public GitHubReleaseUpdateService()
    {
        _httpClient = new HttpClient { Timeout = TimeSpan.FromSeconds(30) };
        _httpClient.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("NOXdock", "0.1.3"));
        _httpClient.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
    }

    public async Task<UpdateCheckResult> CheckForUpdateAsync(string currentVersion, CancellationToken cancellationToken = default)
    {
        try
        {
            using var response = await _httpClient.GetAsync(LatestReleaseApiUrl, cancellationToken).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                return new UpdateCheckResult(false, currentVersion, currentVersion, null, null, null);
            }

            string json = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
            return ParseLatestReleaseJson(json, currentVersion);
        }
        catch (Exception)
        {
            return new UpdateCheckResult(false, currentVersion, currentVersion, null, null, null);
        }
    }

    public static string GetUpdatesDirectory() =>
        Path.Combine(AtomicJsonFileStore.GetAppDataDirectory(), "updates");

    public static void CleanupDownloadedUpdates(string? updatesDirOverride = null)
    {
        string updatesDir = updatesDirOverride ?? GetUpdatesDirectory();
        if (!Directory.Exists(updatesDir))
        {
            return;
        }

        try
        {
            foreach (string file in Directory.EnumerateFiles(updatesDir))
            {
                try
                {
                    File.Delete(file);
                }
                catch (Exception)
                {
                }
            }

            if (!Directory.EnumerateFileSystemEntries(updatesDir).Any())
            {
                Directory.Delete(updatesDir, recursive: false);
            }
        }
        catch (Exception)
        {
        }
    }

    public async Task<bool> DownloadAndLaunchUpdateAsync(
        UpdateCheckResult update,
        IProgress<int>? progress = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(update);
        if (!update.UpdateAvailable || string.IsNullOrWhiteSpace(update.DownloadUrl) || !IsTrustedDownloadUrl(update.DownloadUrl))
        {
            return false;
        }

        CleanupDownloadedUpdates();
        string updatesDir = GetUpdatesDirectory();
        Directory.CreateDirectory(updatesDir);

        string safeName = string.IsNullOrWhiteSpace(update.AssetName)
            ? $"NOXdock({update.LatestVersion})-setup.exe"
            : Path.GetFileName(update.AssetName);
        string targetExe = Path.Combine(updatesDir, safeName);

        using (var response = await _httpClient.GetAsync(update.DownloadUrl, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false))
        {
            if (!response.IsSuccessStatusCode)
            {
                return false;
            }

            long totalBytes = response.Content.Headers.ContentLength ?? -1;
            await using var contentStream = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
            await using var fileStream = File.Create(targetExe);

            byte[] buffer = new byte[81920];
            long totalRead = 0;
            int read;
            while ((read = await contentStream.ReadAsync(buffer, cancellationToken).ConfigureAwait(false)) > 0)
            {
                await fileStream.WriteAsync(buffer.AsMemory(0, read), cancellationToken).ConfigureAwait(false);
                totalRead += read;
                if (totalBytes > 0)
                {
                    progress?.Report((int)(totalRead * 100L / totalBytes));
                }
            }
        }

        Process.Start(new ProcessStartInfo(targetExe, "--update") { UseShellExecute = true });
        return true;
    }

    public void Dispose() => _httpClient.Dispose();

    public static UpdateCheckResult ParseLatestReleaseJson(string json, string currentVersion)
    {
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;

        string tagName = root.TryGetProperty("tag_name", out var tagProp) ? tagProp.GetString() ?? currentVersion : currentVersion;
        string htmlUrl = root.TryGetProperty("html_url", out var urlProp) ? urlProp.GetString() ?? string.Empty : string.Empty;

        string? downloadUrl = null;
        string? assetName = null;
        if (root.TryGetProperty("assets", out var assets) && assets.ValueKind == JsonValueKind.Array)
        {
            foreach (var asset in assets.EnumerateArray())
            {
                string? name = asset.TryGetProperty("name", out var nProp) ? nProp.GetString() : null;
                string? url = asset.TryGetProperty("browser_download_url", out var uProp) ? uProp.GetString() : null;
                if (!string.IsNullOrWhiteSpace(name)
                    && name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)
                    && !string.IsNullOrWhiteSpace(url))
                {
                    assetName = name;
                    downloadUrl = url;
                    break;
                }
            }
        }

        bool isNewer = IsNewerVersion(tagName, currentVersion) && !string.IsNullOrWhiteSpace(downloadUrl);
        return new UpdateCheckResult(isNewer, currentVersion, tagName, downloadUrl, assetName, htmlUrl);
    }

    public static bool IsNewerVersion(string? candidate, string? current) => TryParseSemVer(candidate, out var candVer) && TryParseSemVer(current, out var currVer) && candVer > currVer;

    private static bool TryParseSemVer(string? raw, out Version version)
    {
        version = new Version(0, 0, 0);
        if (string.IsNullOrWhiteSpace(raw))
        {
            return false;
        }

        string cleaned = raw.Trim().TrimStart('v', 'V');
        int dashIndex = cleaned.IndexOf('-');
        if (dashIndex >= 0)
        {
            cleaned = cleaned[..dashIndex];
        }

        return Version.TryParse(cleaned, out version!);
    }

    private static bool IsTrustedDownloadUrl(string url)
    {
        return Uri.TryCreate(url, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps && (uri.Host.Equals("github.com", StringComparison.OrdinalIgnoreCase)
            || uri.Host.EndsWith(".githubusercontent.com", StringComparison.OrdinalIgnoreCase));
    }
}
