using Avalonia.Headless.XUnit;
using Microsoft.Extensions.DependencyInjection;
using NOXdock.App.ViewModels;
using NOXdock.App.Views;
using NOXdock.Core.Media;
using NOXdock.Core.Shell;
using Xunit;

namespace NOXdock.App.Tests;

public sealed class MainWindowHeadlessTests
{
    [AvaloniaFact]
    public void MainWindow_StartsCollapsedAndExpandsToDynamicIslandDimensions()
    {
        var services = new ServiceCollection();
        App.ConfigureServices(services);

        using var provider = services.BuildServiceProvider();
        var viewModel = provider.GetRequiredService<MainWindowViewModel>();
        var window = provider.GetRequiredService<MainWindow>();

        window.Show();

        Assert.Equal(IslandShellState.Collapsed, viewModel.ShellState);
        Assert.False(viewModel.IsExpanded);
        Assert.Equal(MainWindow.CollapsedWidthDip, window.Width);
        Assert.Equal(MainWindow.CollapsedHeightDip, window.Height);

        viewModel.ToggleExpandedCommand.Execute(null);

        Assert.Equal(IslandShellState.ExpandedHome, viewModel.ShellState);
        Assert.True(viewModel.IsExpanded);
        Assert.Equal(MainWindow.ExpandedWindowWidthDip, window.Width);
        Assert.Equal(MainWindow.ExpandedWindowHeightDip, window.Height);

        viewModel.CollapseCommand.Execute(null);

        Assert.Equal(IslandShellState.Collapsed, viewModel.ShellState);
        Assert.False(viewModel.IsExpanded);
    }

    [AvaloniaFact]
    public void MainWindowViewModel_ModuleNavigationAndQuickMenu_WorkCorrectly()
    {
        var viewModel = new MainWindowViewModel();

        Assert.Equal("home", viewModel.ActiveModuleId);
        Assert.True(viewModel.IsHomeActive);

        viewModel.ToggleQuickMenuCommand.Execute(null);
        Assert.True(viewModel.IsQuickMenuOpen);

        viewModel.OpenAppsLauncherCommand.Execute(null);
        Assert.False(viewModel.IsQuickMenuOpen);
        Assert.True(viewModel.IsAppsActive);
        Assert.Equal(IslandShellState.ExpandedModule, viewModel.ShellState);

        viewModel.SelectModuleCommand.Execute("agenda");
        Assert.True(viewModel.IsAgendaActive);

        viewModel.TogglePinCommand.Execute(null);
        Assert.True(viewModel.IsPinned);
    }

    [AvaloniaFact]
    public void MainWindowViewModel_FocusModesNoteAgendaAndTray_AreInteractive()
    {
        var viewModel = new MainWindowViewModel();

        viewModel.SetFocusMinutesCommand.Execute("45");
        Assert.Equal(45, viewModel.FocusDurationMinutes);
        Assert.Equal("45:00", viewModel.FocusFormattedRemaining);

        viewModel.SelectFocusModeCommand.Execute("Work");
        Assert.Equal("Work", viewModel.ActiveFocusMode);
        Assert.Equal(50, viewModel.FocusDurationMinutes);

        viewModel.StartPauseFocusCommand.Execute(null);
        Assert.True(viewModel.IsFocusRunning);

        viewModel.NoteText = "[ ] Ship NOXdock";
        Assert.Single(viewModel.ChecklistItems);
        Assert.False(viewModel.ChecklistItems[0].IsChecked);
        viewModel.ToggleChecklistItemCommand.Execute(viewModel.ChecklistItems[0]);
        Assert.True(viewModel.ChecklistItems[0].IsChecked);

        viewModel.SetAgendaViewCommand.Execute("Month");
        Assert.True(viewModel.IsAgendaMonthMode);
        viewModel.NewAgendaTitle = "Design Review";
        viewModel.AddAgendaEventCommand.Execute(null);
        Assert.Single(viewModel.AgendaEvents);

        viewModel.AddTrayFiles(["C:\\temp\\demo.txt"]);
        Assert.Single(viewModel.TrayFiles);
        viewModel.ToggleMuteCommand.Execute(null);
        Assert.True(viewModel.IsMuted);
    }

    [AvaloniaFact]
    public async Task MainWindowViewModel_RealMediaSessionAndWaveform_UpdateNotchAndTransportAsync()
    {
        var mediaProvider = new FakeMediaSessionProvider();
        var meterProvider = new FakeAudioMeterProvider();
        var viewModel = new MainWindowViewModel(mediaSessionProvider: mediaProvider, audioMeterProvider: meterProvider);

        Assert.False(viewModel.HasActiveMedia);
        Assert.False(viewModel.ShowNotchMedia);

        mediaProvider.Emit(new MediaSessionSnapshot(
            HasSession: true,
            IsPlaying: true,
            Title: "Resonance",
            Artist: "HOME",
            AlbumTitle: "Odyssey",
            SourceAppId: "chrome.exe",
            ThumbnailBytes: null,
            Position: TimeSpan.FromSeconds(42),
            Duration: TimeSpan.FromSeconds(212),
            CanPlayPause: true,
            CanNext: true,
            CanPrevious: true));

        Assert.True(viewModel.HasActiveMedia);
        Assert.True(viewModel.ShowNotchMedia);
        Assert.Equal("Resonance", viewModel.MusicTrackTitle);
        Assert.Equal("HOME", viewModel.MusicTrackSubtitle);
        Assert.Equal("0:42", viewModel.MusicElapsedLabel);
        Assert.Equal("3:32", viewModel.MusicDurationLabel);

        meterProvider.Emit([0.0, 0.5, 1.0, 0.8, 0.4, 0.2]);
        Assert.Equal(3.0, viewModel.WaveformBar0);
        Assert.Equal(10.5, viewModel.WaveformBar1);
        Assert.Equal(18.0, viewModel.WaveformBar2);

        await viewModel.TogglePlayPauseCommand.ExecuteAsync(null);
        await viewModel.NextTrackCommand.ExecuteAsync(null);
        await viewModel.PreviousTrackCommand.ExecuteAsync(null);

        Assert.Equal(1, mediaProvider.PlayPauseCalls);
        Assert.Equal(1, mediaProvider.NextCalls);
        Assert.Equal(1, mediaProvider.PreviousCalls);
    }

    [AvaloniaFact]
    public void SettingsWindow_OpensAndSyncsClockFormatWithIsland()
    {
        var settings = new SettingsViewModel();
        var viewModel = new MainWindowViewModel(settings);
        var settingsWindow = new SettingsWindow(settings);

        settingsWindow.Show();

        settings.SetClockFormatCommand.Execute("24-hour");
        Assert.Equal("24-hour", settings.ClockFormat);
        Assert.Equal(string.Empty, viewModel.FormattedAmPm);

        settings.SetOpenTriggerCommand.Execute("OnClick");
        Assert.False(settings.OpenOnHover);
    }

    [AvaloniaFact]
    public void MainWindowViewModel_OverlapTuckAndProgressiveHover_TransitionStatesCorrectly()
    {
        var viewModel = new MainWindowViewModel();

        Assert.False(viewModel.IsTucked);
        Assert.True(viewModel.ShowTwinDots);

        viewModel.IsCursorNearNotch = true;
        Assert.True(viewModel.IsTucked);
        Assert.False(viewModel.ShowTwinDots);

        // Stage 1 hover: tucked strip -> small notch
        viewModel.IsHoveringNotch = true;
        Assert.False(viewModel.IsTucked);
        Assert.True(viewModel.ShowTwinDots);
        Assert.False(viewModel.IsExpanded);

        // Stage 2 hover: small notch -> complete dashboard
        viewModel.Expand();
        Assert.True(viewModel.IsExpanded);
        Assert.False(viewModel.IsTucked);

        // Collapse back to tucked while cursor is still near
        viewModel.Collapse();
        Assert.False(viewModel.IsExpanded);
        Assert.True(viewModel.IsTucked);

        // Cursor moves away -> returns to 2nd form (small notch)
        viewModel.IsCursorNearNotch = false;
        Assert.False(viewModel.IsTucked);
    }

    private sealed class FakeMediaSessionProvider : IMediaSessionProvider
    {
        public MediaSessionSnapshot CurrentSession { get; private set; } = MediaSessionSnapshot.Empty;
        public int PlayPauseCalls { get; private set; }
        public int NextCalls { get; private set; }
        public int PreviousCalls { get; private set; }

        public event Action<MediaSessionSnapshot>? SessionChanged;

        public void Emit(MediaSessionSnapshot snapshot)
        {
            CurrentSession = snapshot;
            SessionChanged?.Invoke(snapshot);
        }

        public Task StartAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;

        public Task TogglePlayPauseAsync(CancellationToken cancellationToken = default)
        {
            PlayPauseCalls++;
            return Task.CompletedTask;
        }

        public Task NextAsync(CancellationToken cancellationToken = default)
        {
            NextCalls++;
            return Task.CompletedTask;
        }

        public Task PreviousAsync(CancellationToken cancellationToken = default)
        {
            PreviousCalls++;
            return Task.CompletedTask;
        }

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }

    private sealed class FakeAudioMeterProvider : IAudioMeterProvider
    {
        public event Action<IReadOnlyList<double>>? LevelsChanged;

        public void Emit(IReadOnlyList<double> levels) => LevelsChanged?.Invoke(levels);

        public void StartSampling()
        {
        }

        public void StopSampling()
        {
        }

        public void Dispose()
        {
        }
    }
}
