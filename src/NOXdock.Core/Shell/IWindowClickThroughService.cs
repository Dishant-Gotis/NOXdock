namespace NOXdock.Core.Shell;

/// <summary>
/// Controls native window click-through state, cursor polling, and top-edge window overlap detection.
/// </summary>
public interface IWindowClickThroughService
{
    void HideFromTaskSwitcher(nint windowHandle);

    void SetClickThrough(nint windowHandle, bool enabled);

    void SetWindowRegion(nint windowHandle, int widthPx, int heightPx);

    bool TryGetCursorScreenPosition(out int x, out int y);

    bool IsPrimaryMouseButtonDown();

    bool IsAltKeyDown();

    bool IsTopRegionOverlapped(nint selfHandle, int leftPx, int topPx, int rightPx, int bottomPx);
}
