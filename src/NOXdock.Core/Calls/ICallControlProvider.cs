namespace NOXdock.Core.Calls;

/// <summary>
/// Detects active voice/video call sessions and exposes universal mic mute, speaker deafen,
/// window focus, and end-call controls.
/// </summary>
public interface ICallControlProvider : IDisposable
{
    event Action<CallSessionSnapshot>? CallStateChanged;

    CallSessionSnapshot CurrentCall { get; }

    void StartMonitoring();

    void StopMonitoring();

    Task ToggleMicMuteAsync();

    Task ToggleSpeakerMuteAsync();

    Task FocusCallWindowAsync();

    Task EndCallAsync();
}
