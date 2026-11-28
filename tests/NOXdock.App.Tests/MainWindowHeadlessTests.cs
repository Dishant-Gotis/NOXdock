using Avalonia.Headless.XUnit;
using Microsoft.Extensions.DependencyInjection;
using NOXdock.App.ViewModels;
using NOXdock.App.Views;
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
    public void MainWindowViewModel_FocusModesMusicNoteAgendaAndTray_AreInteractive()
    {
        var viewModel = new MainWindowViewModel();

        // Focus & Modes
        viewModel.SetFocusMinutesCommand.Execute("45");
        Assert.Equal(45, viewModel.FocusDurationMinutes);
        Assert.Equal("45:00", viewModel.FocusFormattedRemaining);

        viewModel.SelectFocusModeCommand.Execute("Work");
        Assert.Equal("Work", viewModel.ActiveFocusMode);
        Assert.Equal(50, viewModel.FocusDurationMinutes);

        viewModel.StartPauseFocusCommand.Execute(null);
        Assert.True(viewModel.IsFocusRunning);

        // Music transport
        viewModel.TogglePlayPauseCommand.Execute(null);
        Assert.True(viewModel.IsMusicPlaying);
        string firstTrack = viewModel.MusicTrackTitle;
        viewModel.NextTrackCommand.Execute(null);
        Assert.NotEqual(firstTrack, viewModel.MusicTrackTitle);

        // Note checklist parsing & toggling
        viewModel.NoteText = "[ ] Ship NOXdock";
        Assert.Single(viewModel.ChecklistItems);
        Assert.False(viewModel.ChecklistItems[0].IsChecked);
        viewModel.ToggleChecklistItemCommand.Execute(viewModel.ChecklistItems[0]);
        Assert.True(viewModel.ChecklistItems[0].IsChecked);

        // Agenda Day/Month & Add Event
        viewModel.SetAgendaViewCommand.Execute("Month");
        Assert.True(viewModel.IsAgendaMonthMode);
        viewModel.NewAgendaTitle = "Design Review";
        viewModel.AddAgendaEventCommand.Execute(null);
        Assert.Single(viewModel.AgendaEvents);

        // Tray & Audio
        viewModel.AddTrayFiles(["C:\\temp\\demo.txt"]);
        Assert.Single(viewModel.TrayFiles);
        viewModel.ToggleMuteCommand.Execute(null);
        Assert.True(viewModel.IsMuted);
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
}
