using System.Runtime.InteropServices.WindowsRuntime;
using NOXdock.Core.Media;
using Windows.Media.Control;
using Windows.Storage.Streams;

namespace NOXdock.Platform.Windows.Media;

/// <summary>
/// Tracks active Windows media sessions via <see cref="GlobalSystemMediaTransportControlsSessionManager"/>
/// (Chrome, Edge, Brave, Spotify, VLC, etc.) and exposes immutable snapshots.
/// </summary>
public sealed class WindowsMediaSessionProvider : IMediaSessionProvider, IDisposable
{
    private readonly Lock _gate = new();
    private GlobalSystemMediaTransportControlsSessionManager? _manager;
    private GlobalSystemMediaTransportControlsSession? _activeSession;
    private bool _disposed;

    public MediaSessionSnapshot CurrentSession { get; private set; } = MediaSessionSnapshot.Empty;

    public event Action<MediaSessionSnapshot>? SessionChanged;

    public async Task StartAsync(CancellationToken cancellationToken = default)
    {
        if (_disposed || _manager is not null)
        {
            return;
        }

        try
        {
            var manager = await GlobalSystemMediaTransportControlsSessionManager.RequestAsync().AsTask(cancellationToken);
            if (_disposed)
            {
                return;
            }

            _manager = manager;
            manager.CurrentSessionChanged += OnSessionsUpdatedAsync;
            manager.SessionsChanged += OnSessionsUpdatedAsync;

            await RefreshActiveSessionAsync();
        }
        catch (Exception)
        {
            // Headless / restricted environments without WinRT media broker keep Empty snapshot safely.
        }
    }

    public async Task TogglePlayPauseAsync(CancellationToken cancellationToken = default)
    {
        var session = GetActiveSession();
        if (session is null)
        {
            return;
        }

        try
        {
            await session.TryTogglePlayPauseAsync().AsTask(cancellationToken);
            await UpdateSnapshotFromSessionAsync(session);
        }
        catch (Exception)
        {
            // Ignore transient WinRT COM exceptions if the session closed.
        }
    }

    public async Task NextAsync(CancellationToken cancellationToken = default)
    {
        var session = GetActiveSession();
        if (session is null)
        {
            return;
        }

        try
        {
            await session.TrySkipNextAsync().AsTask(cancellationToken);
        }
        catch (Exception)
        {
        }
    }

    public async Task PreviousAsync(CancellationToken cancellationToken = default)
    {
        var session = GetActiveSession();
        if (session is null)
        {
            return;
        }

        try
        {
            await session.TrySkipPreviousAsync().AsTask(cancellationToken);
        }
        catch (Exception)
        {
        }
    }

    private GlobalSystemMediaTransportControlsSession? GetActiveSession()
    {
        lock (_gate)
        {
            return _activeSession;
        }
    }

    private async void OnSessionsUpdatedAsync(GlobalSystemMediaTransportControlsSessionManager sender, object args)
        => await RefreshActiveSessionAsync();

    private async void OnSessionPropertiesChangedAsync(GlobalSystemMediaTransportControlsSession sender, object args)
        => await UpdateSnapshotFromSessionAsync(sender);

    private async Task RefreshActiveSessionAsync()
    {
        if (_disposed || _manager is null)
        {
            return;
        }

        try
        {
            var chosen = SelectPreferredSession(_manager);
            GlobalSystemMediaTransportControlsSession? previous;

            lock (_gate)
            {
                previous = _activeSession;
                _activeSession = chosen;
            }

            if (!ReferenceEquals(previous, chosen))
            {
                if (previous is not null)
                {
                    previous.MediaPropertiesChanged -= OnSessionPropertiesChangedAsync;
                    previous.PlaybackInfoChanged -= OnSessionPropertiesChangedAsync;
                    previous.TimelinePropertiesChanged -= OnSessionPropertiesChangedAsync;
                }

                if (chosen is not null)
                {
                    chosen.MediaPropertiesChanged += OnSessionPropertiesChangedAsync;
                    chosen.PlaybackInfoChanged += OnSessionPropertiesChangedAsync;
                    chosen.TimelinePropertiesChanged += OnSessionPropertiesChangedAsync;
                }
            }

            await UpdateSnapshotFromSessionAsync(chosen);
        }
        catch (Exception)
        {
        }
    }

    private static GlobalSystemMediaTransportControlsSession? SelectPreferredSession(
        GlobalSystemMediaTransportControlsSessionManager manager)
    {
        var current = manager.GetCurrentSession();
        if (current?.GetPlaybackInfo()?.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing)
        {
            return current;
        }

        foreach (var session in manager.GetSessions())
        {
            if (session.GetPlaybackInfo()?.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing)
            {
                return session;
            }
        }

        return current;
    }

    private async Task UpdateSnapshotFromSessionAsync(GlobalSystemMediaTransportControlsSession? session)
    {
        if (_disposed)
        {
            return;
        }

        if (session is null)
        {
            PublishSnapshot(MediaSessionSnapshot.Empty);
            return;
        }

        try
        {
            var playback = session.GetPlaybackInfo();
            var timeline = session.GetTimelineProperties();
            var mediaProps = await session.TryGetMediaPropertiesAsync();

            byte[]? thumbnailBytes = null;
            if (mediaProps?.Thumbnail is not null)
            {
                thumbnailBytes = await ReadThumbnailBytesAsync(mediaProps.Thumbnail);
            }

            bool isPlaying = playback?.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;
            var controls = playback?.Controls;
            var duration = timeline?.EndTime > TimeSpan.Zero ? timeline.EndTime : TimeSpan.Zero;
            var position = timeline?.Position >= TimeSpan.Zero ? timeline.Position : TimeSpan.Zero;

            var snapshot = new MediaSessionSnapshot(
                HasSession: true,
                IsPlaying: isPlaying,
                Title: mediaProps?.Title ?? string.Empty,
                Artist: mediaProps?.Artist ?? string.Empty,
                AlbumTitle: mediaProps?.AlbumTitle ?? string.Empty,
                SourceAppId: session.SourceAppUserModelId ?? string.Empty,
                ThumbnailBytes: thumbnailBytes,
                Position: position,
                Duration: duration,
                CanPlayPause: (controls?.IsPlayEnabled ?? false) || (controls?.IsPauseEnabled ?? false),
                CanNext: controls?.IsNextEnabled ?? false,
                CanPrevious: controls?.IsPreviousEnabled ?? false);

            PublishSnapshot(snapshot);
        }
        catch (Exception)
        {
        }
    }

    private static async Task<byte[]?> ReadThumbnailBytesAsync(IRandomAccessStreamReference thumbnailRef)
    {
        try
        {
            using var stream = await thumbnailRef.OpenReadAsync();
            if (stream.Size is 0 or > 4 * 1024 * 1024)
            {
                return null;
            }

            byte[] buffer = new byte[stream.Size];
            await stream.ReadAsync(buffer.AsBuffer(), (uint)buffer.Length, InputStreamOptions.None);
            return buffer;
        }
        catch (Exception)
        {
            return null;
        }
    }

    private void PublishSnapshot(MediaSessionSnapshot snapshot)
    {
        CurrentSession = snapshot;
        SessionChanged?.Invoke(snapshot);
    }

    public ValueTask DisposeAsync()
    {
        Dispose();
        return ValueTask.CompletedTask;
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;

        if (_manager is not null)
        {
            _manager.CurrentSessionChanged -= OnSessionsUpdatedAsync;
            _manager.SessionsChanged -= OnSessionsUpdatedAsync;
        }

        lock (_gate)
        {
            if (_activeSession is not null)
            {
                _activeSession.MediaPropertiesChanged -= OnSessionPropertiesChangedAsync;
                _activeSession.PlaybackInfoChanged -= OnSessionPropertiesChangedAsync;
                _activeSession.TimelinePropertiesChanged -= OnSessionPropertiesChangedAsync;
                _activeSession = null;
            }
        }
    }
}
