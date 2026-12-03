using System.Runtime.InteropServices;
using NOXdock.Core.Shell;

namespace NOXdock.Platform.Windows.Windowing;

/// <summary>
/// Win32 implementation of <see cref="IWindowClickThroughService"/> using <c>WS_EX_TRANSPARENT</c>,
/// <c>GetCursorPos</c>, and Z-order window traversal for top-edge overlap detection.
/// </summary>
public sealed partial class WindowsClickThroughService : IWindowClickThroughService
{
    private const int GwlExStyle = -20;
    private const nint WsExTransparent = 0x00000020;
    private const nint WsExToolWindow = 0x00000080;
    private const nint WsExAppWindow = 0x00040000;
    private const int SwHide = 0;
    private const int SwShowNoActivate = 4;
    private const uint SwpNoSize = 0x0001;
    private const uint SwpNoMove = 0x0002;
    private const uint SwpNoZOrder = 0x0004;
    private const uint SwpNoActivate = 0x0010;
    private const uint SwpFrameChanged = 0x0020;
    private const uint GwHwndNext = 2;
    private const uint DwmwaCloaked = 14;
    private const int VkLbutton = 0x01;
    private const int VkMenu = 0x12;

    public static nint ComputeToolWindowExStyle(nint currentStyle) =>
        (currentStyle | WsExToolWindow) & ~WsExAppWindow;

    public void HideFromTaskSwitcher(nint windowHandle)
    {
        if (windowHandle == 0)
        {
            return;
        }

        nint currentStyle = GetWindowLongPtrW(windowHandle, GwlExStyle);
        nint targetStyle = ComputeToolWindowExStyle(currentStyle);
        if (targetStyle == currentStyle)
        {
            return;
        }

        bool wasVisible = IsWindowVisible(windowHandle);
        if (wasVisible)
        {
            _ = ShowWindow(windowHandle, SwHide);
        }

        _ = SetWindowLongPtrW(windowHandle, GwlExStyle, targetStyle);
        _ = SetWindowPos(windowHandle, 0, 0, 0, 0, 0, SwpNoMove | SwpNoSize | SwpNoZOrder | SwpNoActivate | SwpFrameChanged);

        if (wasVisible)
        {
            _ = ShowWindow(windowHandle, SwShowNoActivate);
        }
    }

    public void SetClickThrough(nint windowHandle, bool enabled)
    {
        if (windowHandle == 0)
        {
            return;
        }

        nint currentStyle = GetWindowLongPtrW(windowHandle, GwlExStyle);
        nint withClick = enabled
            ? currentStyle | WsExTransparent
            : currentStyle & ~WsExTransparent;
        nint targetStyle = ComputeToolWindowExStyle(withClick);

        if (targetStyle != currentStyle)
        {
            _ = SetWindowLongPtrW(windowHandle, GwlExStyle, targetStyle);
            _ = SetWindowPos(windowHandle, 0, 0, 0, 0, 0, SwpNoMove | SwpNoSize | SwpNoZOrder | SwpNoActivate | SwpFrameChanged);
        }
    }

    public void SetWindowRegion(nint windowHandle, int widthPx, int heightPx)
    {
        if (windowHandle == 0)
        {
            return;
        }

        if (widthPx <= 0 || heightPx <= 0)
        {
            _ = SetWindowRgn(windowHandle, 0, true);
            return;
        }

        nint region = CreateRectRgn(0, 0, widthPx, heightPx);
        if (region != 0 && SetWindowRgn(windowHandle, region, true) == 0)
        {
            _ = DeleteObject(region);
        }
    }

    public bool TryGetCursorScreenPosition(out int x, out int y)
    {
        if (GetCursorPos(out var pt))
        {
            x = pt.X;
            y = pt.Y;
            return true;
        }

        x = 0;
        y = 0;
        return false;
    }

    public bool IsPrimaryMouseButtonDown() => (GetAsyncKeyState(VkLbutton) & 0x8000) != 0;

    public bool IsAltKeyDown() => (GetAsyncKeyState(VkMenu) & 0x8000) != 0;

    public bool IsTopRegionOverlapped(nint selfHandle, int leftPx, int topPx, int rightPx, int bottomPx)
    {
        for (nint hwnd = GetTopWindow(0); hwnd != 0; hwnd = GetWindow(hwnd, GwHwndNext))
        {
            if (hwnd == selfHandle || !IsWindowVisible(hwnd) || IsIconic(hwnd))
            {
                continue;
            }

            nint exStyle = GetWindowLongPtrW(hwnd, GwlExStyle);
            if ((exStyle & WsExToolWindow) != 0)
            {
                continue;
            }

            if (DwmGetWindowAttribute(hwnd, DwmwaCloaked, out int cloaked, sizeof(int)) == 0 && cloaked != 0)
            {
                continue;
            }

            if (!GetWindowRect(hwnd, out var rect))
            {
                continue;
            }

            if (rect.Right - rect.Left < 80 || rect.Bottom - rect.Top < 40)
            {
                continue;
            }

            string className = GetWindowClassName(hwnd);
            if (className is "Progman" or "WorkerW" or "Shell_TrayWnd" or "Shell_SecondaryTrayWnd" or "Windows.UI.Core.CoreWindow")
            {
                continue;
            }

            bool intersects = rect.Left < rightPx
                && rect.Right > leftPx
                && rect.Top < bottomPx
                && rect.Bottom > topPx;

            if (intersects)
            {
                return true;
            }
        }

        return false;
    }

    private static unsafe string GetWindowClassName(nint hwnd)
    {
        char* buffer = stackalloc char[128];
        int len = GetClassNameW(hwnd, buffer, 128);
        return len > 0 ? new string(buffer, 0, len) : string.Empty;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Point
    {
        public int X;
        public int Y;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Rect
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [LibraryImport("user32.dll")]
    private static partial nint GetWindowLongPtrW(nint hWnd, int nIndex);

    [LibraryImport("user32.dll")]
    private static partial nint SetWindowLongPtrW(nint hWnd, int nIndex, nint dwNewLong);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetWindowPos(nint hWnd, nint hWndInsertAfter, int x, int y, int cx, int cy, uint uFlags);

    [LibraryImport("user32.dll")]
    private static partial int SetWindowRgn(nint hWnd, nint hRgn, [MarshalAs(UnmanagedType.Bool)] bool bRedraw);

    [LibraryImport("gdi32.dll")]
    private static partial nint CreateRectRgn(int x1, int y1, int x2, int y2);

    [LibraryImport("gdi32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool DeleteObject(nint ho);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetCursorPos(out Point lpPoint);

    [LibraryImport("user32.dll")]
    private static partial short GetAsyncKeyState(int vKey);

    [LibraryImport("user32.dll")]
    private static partial nint GetTopWindow(nint hWnd);

    [LibraryImport("user32.dll")]
    private static partial nint GetWindow(nint hWnd, uint uCmd);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool ShowWindow(nint hWnd, int nCmdShow);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool IsWindowVisible(nint hWnd);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool IsIconic(nint hWnd);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetWindowRect(nint hWnd, out Rect lpRect);

    [LibraryImport("user32.dll")]
    private static unsafe partial int GetClassNameW(nint hWnd, char* lpClassName, int nMaxCount);

    [LibraryImport("dwmapi.dll")]
    private static partial int DwmGetWindowAttribute(nint hwnd, uint dwAttribute, out int pvAttribute, int cbAttribute);
}
