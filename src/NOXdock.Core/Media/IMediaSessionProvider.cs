namespace NOXdock.Core.Media;

/// <summary>
/// Monitors active system media sessions (browser tabs, Spotify, local players) and dispatches transport commands.
/// </summary>
public interface IMediaSessionProvider : IAsyncDisposable
{
    MediaSessionSnapshot CurrentSession { get; }

    event Action<MediaSessionSnapshot>? SessionChanged;

    Task StartAsync(CancellationToken cancellationToken = default);

    Task TogglePlayPauseAsync(CancellationToken cancellationToken = default);

    Task NextAsync(CancellationToken cancellationToken = default);

    Task PreviousAsync(CancellationToken cancellationToken = default);
}
