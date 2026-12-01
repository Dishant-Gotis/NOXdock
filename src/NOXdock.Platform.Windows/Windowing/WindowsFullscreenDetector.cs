using System.Runtime.InteropServices;
using NOXdock.Core.Shell;

namespace NOXdock.Platform.Windows.Windowing;

/// <summary>
/// Win32 implementation of <see cref="IFullscreenDetector"/> checking whether the foreground
/// application window covers the entire monitor bounds.
/// </summary>
public sealed partial class WindowsFullscreenDetector : IFullscreenDetector
{
    private const uint MonitorDefaultToNearest = 2;
    private const int MinWindowDimensionPx = 200;

    public bool IsForegroundFullscreen(nint selfHandle)
    {
        nint fg = GetForegroundWindow();
        if (fg == 0 || fg == selfHandle || !IsWindowVisible(fg) || IsIconic(fg))
        {
            return false;
        }

        string className = GetWindowClassName(fg);
        if (className is "Progman" or "WorkerW" or "Shell_TrayWnd" or "Shell_SecondaryTrayWnd" or "Windows.UI.Core.CoreWindow")
        {
            return false;
        }

        if (!GetWindowRect(fg, out var rect))
        {
            return false;
        }

        if (rect.Right - rect.Left < MinWindowDimensionPx || rect.Bottom - rect.Top < MinWindowDimensionPx)
        {
            return false;
        }

        nint monitor = MonitorFromWindow(fg, MonitorDefaultToNearest);
        if (monitor == 0)
        {
            return false;
        }

        var info = new MonitorInfo { CbSize = Marshal.SizeOf<MonitorInfo>() };
        return GetMonitorInfoW(monitor, ref info) && rect.Left <= info.RcMonitor.Left
            && rect.Top <= info.RcMonitor.Top
            && rect.Right >= info.RcMonitor.Right
            && rect.Bottom >= info.RcMonitor.Bottom;
    }

    private static unsafe string GetWindowClassName(nint hwnd)
    {
        char* buffer = stackalloc char[128];
        int len = GetClassNameW(hwnd, buffer, 128);
        return len > 0 ? new string(buffer, 0, len) : string.Empty;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Rect
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MonitorInfo
    {
        public int CbSize;
        public Rect RcMonitor;
        public Rect RcWork;
        public uint DwFlags;
    }

    [LibraryImport("user32.dll")]
    private static partial nint GetForegroundWindow();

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
    private static partial nint MonitorFromWindow(nint hwnd, uint dwFlags);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetMonitorInfoW(nint hMonitor, ref MonitorInfo lpmi);

    [LibraryImport("user32.dll")]
    private static unsafe partial int GetClassNameW(nint hWnd, char* lpClassName, int nMaxCount);
}
