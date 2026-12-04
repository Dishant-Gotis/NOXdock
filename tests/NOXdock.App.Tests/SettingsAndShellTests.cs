using Avalonia.Headless.XUnit;
using NOXdock.App.ViewModels;
using NOXdock.Core.Calls;
using NOXdock.Core.Developers;
using NOXdock.Core.Notifications;
using NOXdock.Core.Shell;
using NOXdock.Core.Updates;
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

        settings.ToggleCodex();
        Assert.True(settings.IsAnyAiBridgeConfigured);
        Assert.Equal("Manage", settings.HomeAiActionLabel);
        Assert.Contains("Connected", settings.HomeAiCardTitle, StringComparison.Ordinal);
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

    [AvaloniaFact]
    public void MainWindowViewModel_LiveAiSession_SurfacesCollapsedNotchOverlay()
    {
        var dev = new StubDeveloperProvider();
        var vm = new MainWindowViewModel(developerActivityProvider: dev);

        dev.Emit(new DeveloperAgentSession("agy-1", "Antigravity IDE", "Working...", "Editing file", DateTimeOffset.Now));

        Assert.True(vm.IsAiBridgeConnected);
        Assert.True(vm.IsDeveloperActive);
        Assert.True(vm.ShowNotchDeveloper);
        Assert.Equal("Antigravity", vm.DeveloperNotchAgentLabel);
        Assert.Equal("Working...", vm.DeveloperNotchStatusLabel);
        Assert.Equal("Antigravity", vm.HomeAiTitle);

        vm.SelectAiAgentTab("Codex");
        Assert.True(vm.IsCodexTabSelected);
        Assert.Equal("Codex CLI", vm.ClaudeModuleHeader);

        vm.SelectAiAgentTab("Antigravity");
        Assert.True(vm.IsAntigravityTabSelected);
        Assert.Equal("Antigravity IDE", vm.ClaudeModuleHeader);

        dev.Emit(new DeveloperAgentSession("agy-1", "AI Bridge", "Idle", "Waiting", DateTimeOffset.Now));
        Assert.False(vm.IsDeveloperActive);
        Assert.False(vm.ShowNotchDeveloper);

        dev.EmitApproval(new DeveloperApprovalRequest("req-1", "Claude Code", "Pick option", "Detail", DateTimeOffset.Now, ["Option A", "Option B"]));
        Assert.True(vm.HasPendingAgentApproval);
        Assert.Equal("Needs input!", vm.DeveloperNotchStatusLabel);
    }

    [AvaloniaFact]
    public async Task MainWindowViewModel_CheckAndInstallUpdate_UpdatesNotchAndSettingsStateAsync()
    {
        var updater = new StubUpdateService();
        var settings = new SettingsViewModel(updater);
        var vm = new MainWindowViewModel(settings: settings);

        await vm.CheckUpdatesAsync();

        Assert.True(settings.IsUpdateAvailable);
        Assert.Equal("v0.2.0", settings.LatestAvailableVersion);
        Assert.Equal("Update v0.2.0", settings.NotchUpdateLabel);
        Assert.True(vm.IsNotificationPeekVisible);

        await vm.InstallUpdateDirectAsync();

        Assert.True(updater.LaunchedUpdate);
        Assert.Equal(100, settings.UpdateProgressPercent);
        Assert.Contains("Updater launched", settings.UpdateStatusText, StringComparison.Ordinal);
    }

    private sealed class StubUpdateService : IAppUpdateService
    {
        public bool LaunchedUpdate { get; private set; }

        public Task<UpdateCheckResult> CheckForUpdateAsync(string currentVersion, CancellationToken cancellationToken = default) =>
            Task.FromResult(new UpdateCheckResult(
                true,
                currentVersion,
                "v0.2.0",
                "https://github.com/Dishant-Gotis/NOXdock/releases/download/v0.2.0/NOXdock(v0.2.0)-setup.exe",
                "NOXdock(v0.2.0)-setup.exe",
                "https://github.com/Dishant-Gotis/NOXdock/releases/tag/v0.2.0"));

        public Task<bool> DownloadAndLaunchUpdateAsync(
            UpdateCheckResult update,
            IProgress<int>? progress = null,
            CancellationToken cancellationToken = default)
        {
            progress?.Report(100);
            LaunchedUpdate = true;
            return Task.FromResult(true);
        }
    }

    private sealed class StubDeveloperProvider : IDeveloperActivityProvider
    {
        public event Action<DeveloperAgentSession>? SessionUpdated;
        public event Action<DeveloperApprovalRequest>? ApprovalRequested;
        public IReadOnlyList<DeveloperAgentSession> ActiveSessions => [];
        public DeveloperApprovalRequest? PendingApproval => null;
        public Task StartAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task RespondToApprovalAsync(string requestId, string decision, string? replyText = null) => Task.CompletedTask;
        public void Emit(DeveloperAgentSession session) => SessionUpdated?.Invoke(session);
        public void EmitApproval(DeveloperApprovalRequest req) => ApprovalRequested?.Invoke(req);
        public void Dispose() { }
    }
}
