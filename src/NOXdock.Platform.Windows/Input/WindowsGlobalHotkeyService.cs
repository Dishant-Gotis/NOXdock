using System.Runtime.InteropServices;
using NOXdock.Core.Shell;

namespace NOXdock.Platform.Windows.Input;

/// <summary>
/// Win32 <c>RegisterHotKey</c> + HWND subclassing implementation of <see cref="IGlobalHotkeyService"/>.
/// </summary>
public sealed partial class WindowsGlobalHotkeyService : IGlobalHotkeyService
{
    private const int GwlpWndProc = -4;
    private const uint WmHotkey = 0x0312;
    private const uint ModAlt = 0x0001;
    private const uint ModControl = 0x0002;
    private const uint ModShift = 0x0004;
    private const uint ModWin = 0x0008;
    private const uint ModNoRepeat = 0x4000;
    private const int HotkeyIdToggle = 0x4E01;
    private const int HotkeyIdTuck = 0x4E02;

    private delegate nint WndProcDelegate(nint hWnd, uint msg, nint wParam, nint lParam);

    private nint _hwnd;
    private nint _previousWndProc;
    private WndProcDelegate? _wndProcDelegate;
    private bool _toggleRegistered;
    private bool _tuckRegistered;

    public event Action? ToggleHotkeyPressed;

    public event Action? TuckHotkeyPressed;

    public bool RegisterHotkeys(nint windowHandle, string toggleShortcut, string tuckShortcut)
    {
        if (windowHandle == 0)
        {
            return false;
        }

        UnregisterHotkeys();
        _hwnd = windowHandle;

        if (_previousWndProc == 0)
        {
            _wndProcDelegate = WindowProc;
            nint newProcPtr = Marshal.GetFunctionPointerForDelegate(_wndProcDelegate);
            _previousWndProc = SetWindowLongPtrW(_hwnd, GwlpWndProc, newProcPtr);
        }

        if (TryParseShortcut(toggleShortcut, out uint toggleMod, out uint toggleVk))
        {
            _toggleRegistered = RegisterHotKey(_hwnd, HotkeyIdToggle, toggleMod | ModNoRepeat, toggleVk);
        }

        if (TryParseShortcut(tuckShortcut, out uint tuckMod, out uint tuckVk))
        {
            _tuckRegistered = RegisterHotKey(_hwnd, HotkeyIdTuck, tuckMod | ModNoRepeat, tuckVk);
        }

        return _toggleRegistered || _tuckRegistered;
    }

    public void UnregisterHotkeys()
    {
        if (_hwnd == 0)
        {
            return;
        }

        if (_toggleRegistered)
        {
            _ = UnregisterHotKey(_hwnd, HotkeyIdToggle);
            _toggleRegistered = false;
        }

        if (_tuckRegistered)
        {
            _ = UnregisterHotKey(_hwnd, HotkeyIdTuck);
            _tuckRegistered = false;
        }
    }

    public void Dispose()
    {
        UnregisterHotkeys();

        if (_hwnd != 0 && _previousWndProc != 0)
        {
            _ = SetWindowLongPtrW(_hwnd, GwlpWndProc, _previousWndProc);
            _previousWndProc = 0;
            _wndProcDelegate = null;
        }

        _hwnd = 0;
    }

    private nint WindowProc(nint hWnd, uint msg, nint wParam, nint lParam)
    {
        if (msg == WmHotkey)
        {
            int id = (int)wParam;
            if (id == HotkeyIdToggle)
            {
                ToggleHotkeyPressed?.Invoke();
                return 0;
            }

            if (id == HotkeyIdTuck)
            {
                TuckHotkeyPressed?.Invoke();
                return 0;
            }
        }

        return _previousWndProc != 0
            ? CallWindowProcW(_previousWndProc, hWnd, msg, wParam, lParam)
            : DefWindowProcW(hWnd, msg, wParam, lParam);
    }

    public static bool TryParseShortcut(string? shortcut, out uint modifiers, out uint virtualKey)
    {
        modifiers = 0;
        virtualKey = 0;

        if (string.IsNullOrWhiteSpace(shortcut))
        {
            return false;
        }

        string[] parts = shortcut.Split('+', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        foreach (string raw in parts)
        {
            string token = raw.ToUpperInvariant();
            switch (token)
            {
                case "CTRL":
                case "CONTROL":
                    modifiers |= ModControl;
                    break;
                case "ALT":
                    modifiers |= ModAlt;
                    break;
                case "SHIFT":
                    modifiers |= ModShift;
                    break;
                case "WIN":
                case "SUPER":
                    modifiers |= ModWin;
                    break;
                case "SPACE":
                    virtualKey = 0x20;
                    break;
                default:
                    if (token.Length == 1 && token[0] is >= 'A' and <= 'Z')
                    {
                        virtualKey = token[0];
                    }
                    else if (token.Length == 1 && token[0] is >= '0' and <= '9')
                    {
                        virtualKey = token[0];
                    }
                    else if (token.StartsWith('F') && int.TryParse(token[1..], out int fn) && fn is >= 1 and <= 12)
                    {
                        virtualKey = (uint)(0x6F + fn);
                    }
                    break;
            }
        }

        return virtualKey != 0;
    }

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool RegisterHotKey(nint hWnd, int id, uint fsModifiers, uint vk);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool UnregisterHotKey(nint hWnd, int id);

    [LibraryImport("user32.dll")]
    private static partial nint SetWindowLongPtrW(nint hWnd, int nIndex, nint dwNewLong);

    [LibraryImport("user32.dll")]
    private static partial nint CallWindowProcW(nint lpPrevWndFunc, nint hWnd, uint msg, nint wParam, nint lParam);

    [LibraryImport("user32.dll")]
    private static partial nint DefWindowProcW(nint hWnd, uint msg, nint wParam, nint lParam);
}
