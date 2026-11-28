using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using NOXdock.Core.Shell;

namespace NOXdock.Platform.Windows.Windowing;

/// <summary>
/// Win32 implementation of <see cref="IWindowClickThroughService"/> using <c>WS_EX_TRANSPARENT</c>,
/// <c>GetCursorPos</c>, and <c>EnumWindows</c> overlap detection.
/// </summary>
public sealed partial class WindowsClickThroughService : IWindowClickThroughService
{
    private const int GwlExStyle = -20;
    private const nint WsExTransparent = 0x00000020;
    private const nint WsExToolWindow = 0x00000080;
    private const uint DwmwaCloaked = 14;
    private const int VkLbutton = 0x01;
    private const int VkMenu = 0x12;

    public void SetClickThrough(nint windowHandle, bool enabled)
    {
        if (windowHandle == 0)
        {
            return;
        }

        nint currentStyle = GetWindowLongPtrW(windowHandle, GwlExStyle);
        nint targetStyle = enabled
            ? currentStyle | WsExTransparent
            : currentStyle & ~WsExTransparent;

        if (targetStyle != currentStyle)
        {
            _ = SetWindowLongPtrW(windowHandle, GwlExStyle, targetStyle);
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

    public unsafe bool IsTopRegionOverlapped(nint selfHandle, int leftPx, int topPx, int rightPx, int bottomPx)
    {
        var context = new EnumContext(selfHandle, leftPx, topPx, rightPx, bottomPx);
        _ = EnumWindows(&EnumWindowsCallback, (nint)(&context));
        return context.Overlapped;
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static unsafe int EnumWindowsCallback(nint hwnd, nint lParam)
    {
        var context = (EnumContext*)lParam;
        if (hwnd == context->SelfHandle || !IsWindowVisible(hwnd) || IsIconic(hwnd))
        {
            return 1;
        }

        nint exStyle = GetWindowLongPtrW(hwnd, GwlExStyle);
        if ((exStyle & WsExToolWindow) != 0)
        {
            return 1;
        }

        if (DwmGetWindowAttribute(hwnd, DwmwaCloaked, out int cloaked, sizeof(int)) == 0 && cloaked != 0)
        {
            return 1;
        }

        if (!GetWindowRect(hwnd, out var rect))
        {
            return 1;
        }

        if (rect.Right - rect.Left < 80 || rect.Bottom - rect.Top < 40)
        {
            return 1;
        }

        string className = GetWindowClassName(hwnd);
        if (className is "Progman" or "WorkerW" or "Shell_TrayWnd" or "Shell_SecondaryTrayWnd" or "Windows.UI.Core.CoreWindow")
        {
            return 1;
        }

        bool intersects = rect.Left < context->RightPx
            && rect.Right > context->LeftPx
            && rect.Top < context->BottomPx
            && rect.Bottom > context->TopPx;

        if (intersects)
        {
            context->Overlapped = true;
            return 0;
        }

        return 1;
    }

    private struct EnumContext(nint selfHandle, int leftPx, int topPx, int rightPx, int bottomPx)
    {
        public readonly nint SelfHandle = selfHandle;
        public readonly int LeftPx = leftPx;
        public readonly int TopPx = topPx;
        public readonly int RightPx = rightPx;
        public readonly int BottomPx = bottomPx;
        public bool Overlapped;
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
    private static partial bool GetCursorPos(out Point lpPoint);

    [LibraryImport("user32.dll")]
    private static partial short GetAsyncKeyState(int vKey);

    [LibraryImport("user32.dll")]
    private static unsafe partial int EnumWindows(delegate* unmanaged[Stdcall]<nint, nint, int> lpEnumFunc, nint lParam);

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
