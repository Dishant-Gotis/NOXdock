namespace NOXdock.Core.Media;

/// <summary>
/// Immutable snapshot of the active system media playback session.
/// </summary>
public sealed record MediaSessionSnapshot(
    bool HasSession,
    bool IsPlaying,
    string Title,
    string Artist,
    string AlbumTitle,
    string SourceAppId,
    byte[]? ThumbnailBytes,
    TimeSpan Position,
    TimeSpan Duration,
    bool CanPlayPause,
    bool CanNext,
    bool CanPrevious)
{
    public static MediaSessionSnapshot Empty { get; } = new(
        HasSession: false,
        IsPlaying: false,
        Title: string.Empty,
        Artist: string.Empty,
        AlbumTitle: string.Empty,
        SourceAppId: string.Empty,
        ThumbnailBytes: null,
        Position: TimeSpan.Zero,
        Duration: TimeSpan.Zero,
        CanPlayPause: false,
        CanNext: false,
        CanPrevious: false);
}
