namespace NOXdock.Core.Shell;

/// <summary>
/// Detects whether the current foreground window is running in fullscreen mode (for Game Mode auto-hide).
/// </summary>
public interface IFullscreenDetector
{
    bool IsForegroundFullscreen(nint selfHandle);
}
