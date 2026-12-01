namespace NOXdock.Core.Updates;

/// <summary>
/// Checks for new NOXdock releases and downloads/launches the in-place updater.
/// </summary>
public interface IAppUpdateService
{
    Task<UpdateCheckResult> CheckForUpdateAsync(string currentVersion, CancellationToken cancellationToken = default);

    Task<bool> DownloadAndLaunchUpdateAsync(
        UpdateCheckResult update,
        IProgress<int>? progress = null,
        CancellationToken cancellationToken = default);
}
