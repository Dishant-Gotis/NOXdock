namespace NOXdock.Core.Calls;

/// <summary>
/// Immutable snapshot of an active voice or video call detected on Windows
/// (WhatsApp, Discord, Teams, Zoom, browser calls, etc.).
/// </summary>
public sealed record CallSessionSnapshot(
    bool IsInCall,
    string AppName,
    string ProcessName,
    int ProcessId,
    bool IsMicMuted,
    bool IsSpeakerMuted,
    DateTimeOffset? StartedAt)
{
    public static readonly CallSessionSnapshot None = new(
        IsInCall: false,
        AppName: string.Empty,
        ProcessName: string.Empty,
        ProcessId: 0,
        IsMicMuted: false,
        IsSpeakerMuted: false,
        StartedAt: null);
}
