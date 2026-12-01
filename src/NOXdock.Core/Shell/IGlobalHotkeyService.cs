namespace NOXdock.Core.Shell;

/// <summary>
/// Manages global Windows hotkeys for toggling and tucking the Dynamic Island.
/// </summary>
public interface IGlobalHotkeyService : IDisposable
{
    event Action? ToggleHotkeyPressed;

    event Action? TuckHotkeyPressed;

    bool RegisterHotkeys(nint windowHandle, string toggleShortcut, string tuckShortcut);

    void UnregisterHotkeys();
}
