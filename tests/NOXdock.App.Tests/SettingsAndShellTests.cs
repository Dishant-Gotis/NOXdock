using Avalonia.Headless.XUnit;
using NOXdock.App.ViewModels;
using NOXdock.Core.Calls;
using NOXdock.Core.Notifications;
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
    public async Task MainWindowViewModel_SuspendAndCheckUpdates_WorkCorrectlyAsync()
    {
        var vm = new MainWindowViewModel();
        await vm.CheckUpdatesAsync();
        Assert.Contains(SettingsViewModel.AppVersionText, vm.QuickStatusBanner, StringComparison.Ordinal);

        vm.SuspendForFullscreen();
        Assert.True(vm.IsSuspended);
        Assert.Equal(IslandShellState.Suspended, vm.ShellState);

        vm.ResumeFromFullscreen();
        Assert.False(vm.IsSuspended);
        Assert.Equal(IslandShellState.Collapsed, vm.ShellState);
    }

    [AvaloniaFact]
    public async Task MainWindowViewModel_CallControlAndNotificationAlerts_UpdateStateAsync()
    {
        var vm = new MainWindowViewModel();

        vm.ApplyCallSnapshot(new CallSessionSnapshot(
            IsInCall: true,
            AppName: "Discord",
            ProcessName: "Discord",
            ProcessId: 1234,
            IsMicMuted: false,
            IsSpeakerMuted: false,
            StartedAt: DateTimeOffset.Now.AddSeconds(-15)));

        Assert.True(vm.IsInCall);
        Assert.True(vm.ShowNotchCall);
        Assert.Equal("Discord", vm.CallAppName);
        Assert.Equal("Mute", vm.CallMicButtonLabel);

        await vm.ToggleCallMicAsync();
        Assert.True(vm.IsCallMicMuted);
        Assert.Equal("Unmute", vm.CallMicButtonLabel);

        await vm.EndCallAsync();
        Assert.False(vm.IsInCall);

        var alert = new NotificationAlertItem(1, "WhatsApp", "Alex", "Hey!", DateTimeOffset.Now);
        vm.ApplyIncomingNotification(alert);
        Assert.True(vm.IsNotificationPeekVisible);
        Assert.Contains("WhatsApp", vm.LatestNotificationBanner, StringComparison.Ordinal);

        vm.UpdateEyeTracking(1.0, -1.0);
        Assert.True(vm.EyeOffsetX > 0);
        Assert.True(vm.EyeOffsetY < 0);
    }
}
