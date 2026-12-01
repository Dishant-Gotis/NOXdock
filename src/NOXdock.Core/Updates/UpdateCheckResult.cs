namespace NOXdock.Core.Updates;

/// <summary>
/// Result of checking GitHub Releases for a newer NOXdock version.
/// </summary>
public sealed record UpdateCheckResult(
    bool UpdateAvailable,
    string CurrentVersion,
    string LatestVersion,
    string? DownloadUrl,
    string? AssetName,
    string? ReleaseNotesUrl);
