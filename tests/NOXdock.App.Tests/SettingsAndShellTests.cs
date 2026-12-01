using Avalonia.Headless.XUnit;
using NOXdock.App.ViewModels;
using NOXdock.Core.Shell;
using Xunit;

namespace NOXdock.App.Tests;

public sealed class SettingsAndShellTests
{
    [AvaloniaFact]
    public void SettingsViewModel_SectionNavigationAndSearchFilter_UpdateVisibility()
    {
        var settings = new SettingsViewModel();
        Assert.True(settings.IsHomeSectionVisible);
        Assert.False(settings.IsIslandSectionVisible);

        settings.SelectSection("Island");
        Assert.False(settings.IsHomeSectionVisible);
        Assert.True(settings.IsIslandSectionVisible);

        settings.SearchQuery = "shortcut";
        Assert.True(settings.IsGeneralSectionVisible);
        Assert.False(settings.IsIslandSectionVisible);

        settings.SetIslandSize("Large");
        settings.SetIslandStyle("Floating");
        settings.ResetShortcuts();
        Assert.Equal("Large", settings.IslandSize);
        Assert.Equal("Floating", settings.IslandStyle);
        Assert.Equal("Ctrl + Alt + T", settings.HotkeyToggle);
    }

    [AvaloniaFact]
    public void MainWindowViewModel_SuspendAndCheckUpdates_WorkCorrectly()
    {
        var vm = new MainWindowViewModel();
        vm.CheckUpdates();
        Assert.Contains(SettingsViewModel.AppVersionText, vm.QuickStatusBanner, StringComparison.Ordinal);

        vm.SuspendForFullscreen();
        Assert.True(vm.IsSuspended);
        Assert.Equal(IslandShellState.Suspended, vm.ShellState);

        vm.ResumeFromFullscreen();
        Assert.False(vm.IsSuspended);
        Assert.Equal(IslandShellState.Collapsed, vm.ShellState);
    }
}
