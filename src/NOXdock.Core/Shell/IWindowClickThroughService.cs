namespace NOXdock.Core.Shell;

/// <summary>
/// Controls native window click-through state, cursor polling, and top-edge window overlap detection.
/// </summary>
public interface IWindowClickThroughService
{
    void SetClickThrough(nint windowHandle, bool enabled);

    bool TryGetCursorScreenPosition(out int x, out int y);

    bool IsPrimaryMouseButtonDown();

    bool IsAltKeyDown();

    bool IsTopRegionOverlapped(nint selfHandle, int leftPx, int topPx, int rightPx, int bottomPx);
}
