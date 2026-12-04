using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Globalization;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using NOXdock.Core.Calls;
using NOXdock.Core.Developers;
using NOXdock.Core.Media;
using NOXdock.Core.Notifications;
using NOXdock.Core.Shell;
using NOXdock.Infrastructure.Developers;
using NOXdock.Infrastructure.Persistence;

namespace NOXdock.App.ViewModels;

/// <summary>
/// Root ViewModel driving the Dynamic Island shell state, live clock, module navigation,
/// real Windows media sessions, and real-time audio waveform metering.
/// </summary>
public sealed partial class MainWindowViewModel : ObservableObject
{
    private readonly TimeProvider _timeProvider;
    private readonly IMediaSessionProvider? _mediaSessionProvider;
    private readonly IAudioMeterProvider? _audioMeterProvider;
    private readonly INotificationFeedProvider? _notificationProvider;
    private readonly ICallControlProvider? _callControlProvider;
    private readonly IDeveloperActivityProvider? _developerActivityProvider;
    private readonly DispatcherTimer? _clockTimer;
    private readonly IslandShellCoordinator _shellCoordinator = new();
    private readonly Dictionary<string, DeveloperAgentSession> _agentSessions = new(StringComparer.OrdinalIgnoreCase);
    private DateTimeOffset? _callStartedAt;
    private DateTimeOffset _peekExpiresAt;
    private DateTimeOffset _developerActiveExpiresAt;
    private byte[]? _lastThumbnailBytes;

    public SettingsViewModel Settings { get; }

    public event Action<string>? OpenSettingsRequested;
    public event Action? QuitRequested;
    public event Action? OpenTrayFilePickerRequested;
    public event Action<string>? CopyTextToClipboardRequested;
    public event Action? CaptureClipboardRequested;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsExpanded))]
    [NotifyPropertyChangedFor(nameof(IsSuspended))]
    [NotifyPropertyChangedFor(nameof(IsTucked))]
    [NotifyPropertyChangedFor(nameof(ShowNotchDeveloper))]
    [NotifyPropertyChangedFor(nameof(ShowNotchMedia))]
    [NotifyPropertyChangedFor(nameof(ShowNotchPeek))]
    [NotifyPropertyChangedFor(nameof(ShowNotchCall))]
    [NotifyPropertyChangedFor(nameof(ShowTwinDots))]
    public partial IslandShellState ShellState { get; set; } = IslandShellState.Collapsed;

    public bool IsExpanded => ShellState is IslandShellState.ExpandedHome or IslandShellState.ExpandedModule;

    public bool IsSuspended => ShellState == IslandShellState.Suspended;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsTucked))]
    [NotifyPropertyChangedFor(nameof(ShowNotchDeveloper))]
    [NotifyPropertyChangedFor(nameof(ShowNotchMedia))]
    [NotifyPropertyChangedFor(nameof(ShowNotchPeek))]
    [NotifyPropertyChangedFor(nameof(ShowNotchCall))]
    [NotifyPropertyChangedFor(nameof(ShowTwinDots))]
    public partial bool IsCursorNearNotch { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsTucked))]
    [NotifyPropertyChangedFor(nameof(ShowNotchDeveloper))]
    [NotifyPropertyChangedFor(nameof(ShowNotchMedia))]
    [NotifyPropertyChangedFor(nameof(ShowNotchPeek))]
    [NotifyPropertyChangedFor(nameof(ShowNotchCall))]
    [NotifyPropertyChangedFor(nameof(ShowTwinDots))]
    public partial bool IsHoveringNotch { get; set; }

    public bool IsTucked => !IsExpanded && IsCursorNearNotch && !IsHoveringNotch;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowNotchMedia))]
    public partial bool HasActiveMedia { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowNotchDeveloper))]
    [NotifyPropertyChangedFor(nameof(ShowNotchMedia))]
    public partial bool IsDeveloperActive { get; set; }

    public bool ShowNotchDeveloper => !IsExpanded && !IsTucked && !IsInCall && !IsNotificationPeekVisible && IsDeveloperActive;

    public bool ShowNotchMedia => !IsExpanded && !IsTucked && !IsInCall && !IsNotificationPeekVisible && !IsDeveloperActive && HasActiveMedia;

    public bool ShowNotchPeek => !IsExpanded && !IsTucked && IsNotificationPeekVisible;

    public bool ShowNotchCall => !IsExpanded && !IsTucked && IsInCall;

    public bool ShowTwinDots => Settings.ShowRobosEyes && !IsTucked && !IsInCall && !IsNotificationPeekVisible;

    [ObservableProperty]
    public partial bool IsPinned { get; set; }

    [ObservableProperty]
    public partial bool IsQuickMenuOpen { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsHomeActive))]
    [NotifyPropertyChangedFor(nameof(IsClaudeActive))]
    [NotifyPropertyChangedFor(nameof(IsMusicActive))]
    [NotifyPropertyChangedFor(nameof(IsMessagesActive))]
    [NotifyPropertyChangedFor(nameof(IsFocusActive))]
    [NotifyPropertyChangedFor(nameof(IsModesActive))]
    [NotifyPropertyChangedFor(nameof(IsTrayActive))]
    [NotifyPropertyChangedFor(nameof(IsClipsActive))]
    [NotifyPropertyChangedFor(nameof(IsNoteActive))]
    [NotifyPropertyChangedFor(nameof(IsAgendaActive))]
    [NotifyPropertyChangedFor(nameof(IsMailActive))]
    [NotifyPropertyChangedFor(nameof(IsAlertsActive))]
    [NotifyPropertyChangedFor(nameof(IsAppsActive))]
    [NotifyPropertyChangedFor(nameof(AmbientGlowColor))]
    public partial string ActiveModuleId { get; set; } = "home";

    public bool IsHomeActive => ActiveModuleId == "home";
    public bool IsClaudeActive => ActiveModuleId == "claude";
    public bool IsMusicActive => ActiveModuleId == "music";
    public bool IsMessagesActive => ActiveModuleId == "messages";
    public bool IsFocusActive => ActiveModuleId == "focus";
    public bool IsModesActive => ActiveModuleId == "modes";
    public bool IsTrayActive => ActiveModuleId == "tray";
    public bool IsClipsActive => ActiveModuleId == "clips";
    public bool IsNoteActive => ActiveModuleId == "note";
    public bool IsAgendaActive => ActiveModuleId == "agenda";
    public bool IsMailActive => ActiveModuleId == "mail";
    public bool IsAlertsActive => ActiveModuleId == "alerts";
    public bool IsAppsActive => ActiveModuleId == "apps";

    public Color AmbientGlowColor => ActiveModuleId switch
    {
        "home" or "music" or "mail" => Color.FromArgb(0x55, 0x88, 0x1D, 0x3A),
        "focus" or "modes" => Color.FromArgb(0x55, 0x4C, 0x26, 0x8F),
        "agenda" => Color.FromArgb(0x55, 0x14, 0x64, 0x8F),
        "claude" => Color.FromArgb(0x55, 0x9A, 0x4B, 0x16),
        _ => Color.FromArgb(0x38, 0x60, 0x70, 0x90)
    };

    // Clock & Status
    [ObservableProperty]
    public partial string FormattedTime { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string FormattedAmPm { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string FormattedDate { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string BatterySummary { get; set; } = "-10% · 23:58:58";

    [ObservableProperty]
    public partial string StatusSummary { get; set; } = "NOXdock dynamic island active";

    [ObservableProperty]
    public partial string QuickStatusBanner { get; set; } = string.Empty;

    // Audio
    [ObservableProperty]
    public partial double VolumeLevel { get; set; } = 65;

    [ObservableProperty]
    public partial bool IsMuted { get; set; }

    // Music Player & Live Waveform
    [ObservableProperty]
    public partial bool IsMusicPlaying { get; set; }

    [ObservableProperty]
    public partial string MusicTrackTitle { get; set; } = "Nothing is playing";

    [ObservableProperty]
    public partial string MusicTrackSubtitle { get; set; } = "Play music in any browser tab, Spotify, or player.";

    [ObservableProperty]
    public partial string HomeMediaSummary { get; set; } = "Nothing playing";

    [ObservableProperty]
    public partial Bitmap? MediaThumbnail { get; set; }

    [ObservableProperty]
    public partial int MusicPositionSeconds { get; set; }

    [ObservableProperty]
    public partial int MusicDurationSeconds { get; set; } = 1;

    [ObservableProperty]
    public partial string MusicElapsedLabel { get; set; } = "0:00";

    [ObservableProperty]
    public partial string MusicDurationLabel { get; set; } = "0:00";

    [ObservableProperty]
    public partial double WaveformBar0 { get; set; } = 3.0;

    [ObservableProperty]
    public partial double WaveformBar1 { get; set; } = 3.0;

    [ObservableProperty]
    public partial double WaveformBar2 { get; set; } = 3.0;

    [ObservableProperty]
    public partial double WaveformBar3 { get; set; } = 3.0;

    [ObservableProperty]
    public partial double WaveformBar4 { get; set; } = 3.0;

    [ObservableProperty]
    public partial double WaveformBar5 { get; set; } = 3.0;

    // Focus Timer & Modes
    [ObservableProperty]
    public partial int FocusDurationMinutes { get; set; } = 25;

    [ObservableProperty]
    public partial int FocusRemainingSeconds { get; set; } = 25 * 60;

    [ObservableProperty]
    public partial bool IsFocusRunning { get; set; }

    [ObservableProperty]
    public partial string FocusFormattedRemaining { get; set; } = "25:00";

    [ObservableProperty]
    public partial string HomeFocusSubtitle { get; set; } = "Focus, ready";

    [ObservableProperty]
    public partial string FocusDoneAtText { get; set; } = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsWorkMode))]
    [NotifyPropertyChangedFor(nameof(IsStudyMode))]
    [NotifyPropertyChangedFor(nameof(IsSleepMode))]
    [NotifyPropertyChangedFor(nameof(IsGameMode))]
    public partial string ActiveFocusMode { get; set; } = "Work";

    public bool IsWorkMode => ActiveFocusMode == "Work";
    public bool IsStudyMode => ActiveFocusMode == "Study";
    public bool IsSleepMode => ActiveFocusMode == "Sleep";
    public bool IsGameMode => ActiveFocusMode == "Game";

    [ObservableProperty]
    public partial bool BlockDistractions { get; set; }

    [ObservableProperty]
    public partial bool OnlyClaudeCanReach { get; set; }

    [ObservableProperty]
    public partial bool KeepMusicOn { get; set; } = true;

    // Tray
    public ObservableCollection<TrayFileItem> TrayFiles { get; } = [];

    [ObservableProperty]
    public partial string TrayStatusText { get; set; } = "They wait here until you drag them out. Click to open.";

    // Clipboard
    public ObservableCollection<ClipItem> ClipboardItems { get; } =
    [
        new("TEXT", "NOXdock local clipboard ready — click Capture or copy text.", "NOXdock local clipboard ready — click Capture or copy text.", "NOW")
    ];

    // Note
    [ObservableProperty]
    public partial string NoteText { get; set; } = string.Empty;

    public ObservableCollection<NoteChecklistItem> ChecklistItems { get; } = [];

    // Agenda
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsAgendaDayMode))]
    [NotifyPropertyChangedFor(nameof(IsAgendaMonthMode))]
    public partial string AgendaViewMode { get; set; } = "Day";

    public bool IsAgendaDayMode => AgendaViewMode == "Day";
    public bool IsAgendaMonthMode => AgendaViewMode == "Month";

    [ObservableProperty]
    public partial bool IsAddingAgendaEvent { get; set; }

    [ObservableProperty]
    public partial string NewAgendaTitle { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string NewAgendaTime { get; set; } = "15:00";

    [ObservableProperty]
    public partial string AgendaHeaderText { get; set; } = "Nothing planned";

    [ObservableProperty]
    public partial double CurrentTimelineOffset { get; set; } = 280;

    public ObservableCollection<AgendaEventItem> AgendaEvents { get; } = [];

    // Mail & Chat
    [ObservableProperty]
    public partial int UnreadMailCount { get; set; } = 12;

    [ObservableProperty]
    public partial string ChatPromptText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string ChatReplyText { get; set; } = "Ask Robo anything or connect Claude Code or Codex in Settings.";

    // Notification Alerts
    public ObservableCollection<NotificationAlertItem> Notifications { get; } = [];

    [ObservableProperty]
    public partial bool HasNotifications { get; set; }

    [ObservableProperty]
    public partial int UnreadNotificationCount { get; set; }

    [ObservableProperty]
    public partial string LatestNotificationBanner { get; set; } = "No new Windows notifications";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowNotchDeveloper))]
    [NotifyPropertyChangedFor(nameof(ShowNotchMedia))]
    [NotifyPropertyChangedFor(nameof(ShowNotchPeek))]
    [NotifyPropertyChangedFor(nameof(ShowTwinDots))]
    public partial bool IsNotificationPeekVisible { get; set; }

    [ObservableProperty]
    public partial string NotificationAccessLabel { get; set; } = "Enable Windows notification access";

    // Call Control (WhatsApp, Discord, Teams, Zoom, browser calls)
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowNotchCall))]
    [NotifyPropertyChangedFor(nameof(ShowNotchDeveloper))]
    [NotifyPropertyChangedFor(nameof(ShowNotchMedia))]
    [NotifyPropertyChangedFor(nameof(ShowTwinDots))]
    public partial bool IsInCall { get; set; }

    [ObservableProperty]
    public partial string CallAppName { get; set; } = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CallMicButtonLabel))]
    public partial bool IsCallMicMuted { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CallSpeakerButtonLabel))]
    public partial bool IsCallSpeakerMuted { get; set; }

    [ObservableProperty]
    public partial string CallDurationText { get; set; } = "00:00";

    public string CallMicButtonLabel => IsCallMicMuted ? "Unmute" : "Mute";

    public string CallSpeakerButtonLabel => IsCallSpeakerMuted ? "Undeafen" : "Deafen";

    // Two-Way AI Agent Handshake (O-007)
    [ObservableProperty]
    public partial string ClaudeModuleHeader { get; set; } = "AI Bridge";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsAutoAgentTabSelected))]
    [NotifyPropertyChangedFor(nameof(IsAntigravityTabSelected))]
    [NotifyPropertyChangedFor(nameof(IsClaudeTabSelected))]
    [NotifyPropertyChangedFor(nameof(IsCodexTabSelected))]
    public partial string SelectedAiAgentTab { get; set; } = "Auto";

    public bool IsAutoAgentTabSelected => SelectedAiAgentTab == "Auto";
    public bool IsAntigravityTabSelected => SelectedAiAgentTab == "Antigravity";
    public bool IsClaudeTabSelected => SelectedAiAgentTab == "Claude";
    public bool IsCodexTabSelected => SelectedAiAgentTab == "Codex";

    [ObservableProperty]
    public partial bool IsAiBridgeConnected { get; set; }

    [ObservableProperty]
    public partial string DeveloperNotchAgentLabel { get; set; } = "AI";

    [ObservableProperty]
    public partial string DeveloperNotchStatusLabel { get; set; } = "Working...";

    [ObservableProperty]
    public partial string HomeAiTitle { get; set; } = "Connect";

    [ObservableProperty]
    public partial string HomeAiSubtitle { get; set; } = "in Settings";

    [ObservableProperty]
    public partial string ClaudeCodeStatusTitle { get; set; } = "See right away what Claude Code is doing";

    [ObservableProperty]
    public partial string ClaudeCodeStatusSubtitle { get; set; } = "Working, a question, done or an error: NOXdock shows it live.";

    [ObservableProperty]
    public partial bool HasPendingAgentApproval { get; set; }

    [ObservableProperty]
    public partial string PendingApprovalRequestId { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string PendingApprovalAgent { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string PendingApprovalSummary { get; set; } = string.Empty;

    public ObservableCollection<string> PendingApprovalOptions { get; } = [];

    [ObservableProperty]
    public partial bool HasPendingApprovalOptions { get; set; }

    // Cursor-tracking Robo Eyes
    [ObservableProperty]
    public partial double EyeOffsetX { get; set; }

    [ObservableProperty]
    public partial double EyeOffsetY { get; set; }

    public MainWindowViewModel(
        SettingsViewModel? settings = null,
        IMediaSessionProvider? mediaSessionProvider = null,
        IAudioMeterProvider? audioMeterProvider = null,
        TimeProvider? timeProvider = null,
        INotificationFeedProvider? notificationProvider = null,
        ICallControlProvider? callControlProvider = null,
        IDeveloperActivityProvider? developerActivityProvider = null)
    {
        Settings = settings ?? new SettingsViewModel();
        _mediaSessionProvider = mediaSessionProvider;
        _audioMeterProvider = audioMeterProvider;
        _timeProvider = timeProvider ?? TimeProvider.System;
        _notificationProvider = notificationProvider;
        _callControlProvider = callControlProvider;
        _developerActivityProvider = developerActivityProvider;

        Settings.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(SettingsViewModel.ClockFormat))
            {
                UpdateClock();
            }
            else if (e.PropertyName == nameof(SettingsViewModel.ShowRobosEyes))
            {
                OnPropertyChanged(nameof(ShowTwinDots));
            }
            else if (e.PropertyName == nameof(SettingsViewModel.IsClaudeCodeEnabled))
            {
                SyncClaudeStatusText();
            }
        };

        SyncClaudeStatusText();

        UpdateClock();
        UpdateFocusDisplays();

        if (_mediaSessionProvider is not null)
        {
            _mediaSessionProvider.SessionChanged += OnMediaSessionChanged;
            _ = _mediaSessionProvider.StartAsync();
        }

        if (_audioMeterProvider is not null)
        {
            _audioMeterProvider.LevelsChanged += OnAudioLevelsChanged;
            _audioMeterProvider.StartSampling();
        }

        if (_notificationProvider is not null)
        {
            _notificationProvider.NotificationReceived += OnNotificationReceived;
            _notificationProvider.NotificationsChanged += OnNotificationsChanged;
            _ = RequestNotificationAccessAsync();
        }

        if (_callControlProvider is not null)
        {
            _callControlProvider.CallStateChanged += OnCallStateChanged;
            _callControlProvider.StartMonitoring();
        }

        if (_developerActivityProvider is not null)
        {
            _developerActivityProvider.SessionUpdated += OnDeveloperSessionUpdated;
            _developerActivityProvider.ApprovalRequested += OnDeveloperApprovalRequested;
            _ = _developerActivityProvider.StartAsync();
        }

        if (Dispatcher.UIThread is not null)
        {
            _clockTimer = new DispatcherTimer(TimeSpan.FromSeconds(1), DispatcherPriority.Normal, (_, _) => OnSecondTick());
            _clockTimer.Start();
        }
    }

    partial void OnNoteTextChanged(string value) => RebuildChecklist(value);

    private void OnMediaSessionChanged(MediaSessionSnapshot snapshot)
    {
        if (Dispatcher.UIThread is not null && !Dispatcher.UIThread.CheckAccess())
        {
            Dispatcher.UIThread.Post(() => ApplyMediaSnapshot(snapshot));
            return;
        }

        ApplyMediaSnapshot(snapshot);
    }

    public void ApplyMediaSnapshot(MediaSessionSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);

        HasActiveMedia = snapshot.HasSession && (snapshot.IsPlaying || !string.IsNullOrWhiteSpace(snapshot.Title));
        IsMusicPlaying = snapshot.IsPlaying;

        if (!HasActiveMedia)
        {
            MusicTrackTitle = "Nothing is playing";
            MusicTrackSubtitle = "Play music in any browser tab, Spotify, or player.";
            HomeMediaSummary = "Nothing playing";
            MusicPositionSeconds = 0;
            MusicDurationSeconds = 1;
            MusicElapsedLabel = "0:00";
            MusicDurationLabel = "0:00";
            UpdateThumbnail(null);
            return;
        }

        string title = string.IsNullOrWhiteSpace(snapshot.Title) ? "Playing media" : snapshot.Title;
        string artist = string.IsNullOrWhiteSpace(snapshot.Artist) ? snapshot.SourceAppId : snapshot.Artist;

        MusicTrackTitle = title;
        MusicTrackSubtitle = string.IsNullOrWhiteSpace(artist) ? "Active media session" : artist;
        HomeMediaSummary = title;

        int durationSec = Math.Max(1, (int)snapshot.Duration.TotalSeconds);
        int positionSec = Math.Clamp((int)snapshot.Position.TotalSeconds, 0, durationSec);

        MusicDurationSeconds = durationSec;
        MusicPositionSeconds = positionSec;
        MusicDurationLabel = FormatMinSec(durationSec);
        MusicElapsedLabel = FormatMinSec(positionSec);

        UpdateThumbnail(snapshot.ThumbnailBytes);
    }

    private void UpdateThumbnail(byte[]? bytes)
    {
        if (bytes is null || bytes.Length == 0)
        {
            if (_lastThumbnailBytes is not null)
            {
                _lastThumbnailBytes = null;
                MediaThumbnail?.Dispose();
                MediaThumbnail = null;
            }

            return;
        }

        if (_lastThumbnailBytes is not null && _lastThumbnailBytes.AsSpan().SequenceEqual(bytes))
        {
            return;
        }

        try
        {
            using var ms = new MemoryStream(bytes, writable: false);
            var bitmap = new Bitmap(ms);
            var old = MediaThumbnail;
            MediaThumbnail = bitmap;
            _lastThumbnailBytes = bytes;
            old?.Dispose();
        }
        catch (Exception)
        {
            // Ignore malformed thumbnail payloads.
        }
    }

    private void OnAudioLevelsChanged(IReadOnlyList<double> levels)
    {
        if (Dispatcher.UIThread is not null && !Dispatcher.UIThread.CheckAccess())
        {
            Dispatcher.UIThread.Post(() => ApplyWaveformLevels(levels));
            return;
        }

        ApplyWaveformLevels(levels);
    }

    public void ApplyWaveformLevels(IReadOnlyList<double> levels)
    {
        ArgumentNullException.ThrowIfNull(levels);
        if (levels.Count < 6)
        {
            return;
        }

        const double minHeight = 3.0;
        const double maxExtra = 15.0;

        WaveformBar0 = minHeight + (Math.Clamp(levels[0], 0.0, 1.0) * maxExtra);
        WaveformBar1 = minHeight + (Math.Clamp(levels[1], 0.0, 1.0) * maxExtra);
        WaveformBar2 = minHeight + (Math.Clamp(levels[2], 0.0, 1.0) * maxExtra);
        WaveformBar3 = minHeight + (Math.Clamp(levels[3], 0.0, 1.0) * maxExtra);
        WaveformBar4 = minHeight + (Math.Clamp(levels[4], 0.0, 1.0) * maxExtra);
        WaveformBar5 = minHeight + (Math.Clamp(levels[5], 0.0, 1.0) * maxExtra);
    }

    private void OnSecondTick()
    {
        UpdateClock();

        if (IsFocusRunning && FocusRemainingSeconds > 0)
        {
            FocusRemainingSeconds--;
            if (FocusRemainingSeconds == 0)
            {
                IsFocusRunning = false;
                HomeFocusSubtitle = "Focus complete!";
                Settings.TasksDoneCount++;
            }

            UpdateFocusDisplays();
        }

        if (IsMusicPlaying && MusicDurationSeconds > 1 && MusicPositionSeconds < MusicDurationSeconds)
        {
            MusicPositionSeconds++;
            MusicElapsedLabel = FormatMinSec(MusicPositionSeconds);
        }
    }

    public void UpdateClock()
    {
        var now = _timeProvider.GetLocalNow();
        bool use24Hour = Settings.ClockFormat == "24-hour";

        FormattedTime = now.ToString(use24Hour ? "HH:mm" : "h:mm", CultureInfo.InvariantCulture);
        FormattedAmPm = use24Hour ? string.Empty : now.ToString("tt", CultureInfo.InvariantCulture);
        FormattedDate = now.ToString("ddd d MMM", CultureInfo.InvariantCulture).ToUpperInvariant();

        double hoursFromEight = Math.Clamp(now.Hour + (now.Minute / 60.0) - 8.0, 0.0, 12.0);
        CurrentTimelineOffset = hoursFromEight / 12.0 * 560.0;

        UpdateFocusDoneAt();

        if (IsInCall && _callStartedAt is { } started)
        {
            int elapsed = Math.Max(0, (int)(now - started).TotalSeconds);
            CallDurationText = FormatMinSec(elapsed);
        }

        if (IsNotificationPeekVisible && now >= _peekExpiresAt)
        {
            IsNotificationPeekVisible = false;
        }

        if (IsDeveloperActive && !HasPendingAgentApproval && now >= _developerActiveExpiresAt)
        {
            IsDeveloperActive = false;
            HomeAiTitle = Settings.IsClaudeCodeEnabled || Settings.IsCodexEnabled ? "AI Ready" : "Connect";
            HomeAiSubtitle = Settings.IsClaudeCodeEnabled || Settings.IsCodexEnabled ? "Claude · Antigravity · Codex" : "in Settings";
        }
    }

    [RelayCommand]
    public void Expand()
    {
        _shellCoordinator.ExpandModule(ActiveModuleId);
        ShellState = _shellCoordinator.CurrentState;
        StatusSummary = $"Shell state: {ShellState}";
    }

    [RelayCommand]
    public void Collapse()
    {
        IsQuickMenuOpen = false;
        IsHoveringNotch = false;
        _shellCoordinator.Collapse();
        ShellState = _shellCoordinator.CurrentState;
        StatusSummary = "Shell state: Collapsed";
    }

    public void SuspendForFullscreen()
    {
        _shellCoordinator.Suspend();
        ShellState = _shellCoordinator.CurrentState;
    }

    public void ResumeFromFullscreen()
    {
        _shellCoordinator.Resume();
        ShellState = _shellCoordinator.CurrentState;
    }

    [RelayCommand]
    public void ToggleExpanded()
    {
        if (IsExpanded)
        {
            Collapse();
        }
        else
        {
            Expand();
        }
    }

    [RelayCommand]
    public void TogglePin() => IsPinned = !IsPinned;

    [RelayCommand]
    public void SelectModule(string? moduleId)
    {
        if (string.IsNullOrWhiteSpace(moduleId))
        {
            return;
        }

        IsQuickMenuOpen = false;
        ActiveModuleId = moduleId;
        ShellState = moduleId == "home" ? IslandShellState.ExpandedHome : IslandShellState.ExpandedModule;
        StatusSummary = $"Module active: {moduleId}";
    }

    [RelayCommand]
    public void ToggleQuickMenu() => IsQuickMenuOpen = !IsQuickMenuOpen;

    [RelayCommand]
    public void OpenAppsLauncher()
    {
        IsQuickMenuOpen = false;
        ActiveModuleId = "apps";
        ShellState = IslandShellState.ExpandedModule;
    }

    [RelayCommand]
    public void OpenSettings(string? section)
    {
        IsQuickMenuOpen = false;
        string targetSection = string.IsNullOrWhiteSpace(section) ? "Home" : section;
        Settings.SelectSection(targetSection);
        OpenSettingsRequested?.Invoke(targetSection);
    }

    [RelayCommand]
    public async Task CheckUpdatesAsync()
    {
        IsQuickMenuOpen = false;
        await Settings.CheckForUpdatesAsync();
        QuickStatusBanner = Settings.UpdateStatusText;
        if (Settings.IsUpdateAvailable)
        {
            ApplyIncomingNotification(new NotificationAlertItem(
                90001,
                "NOXdock",
                $"Update {Settings.LatestAvailableVersion} ready",
                "Click Update in the notch or Settings to install automatically.",
                _timeProvider.GetLocalNow()));
        }

        OpenSettings("News");
    }

    [RelayCommand]
    public async Task InstallUpdateDirectAsync()
    {
        if (!Settings.IsUpdateAvailable)
        {
            await CheckUpdatesAsync();
            return;
        }

        QuickStatusBanner = $"Downloading {Settings.LatestAvailableVersion}...";
        await Settings.InstallUpdateAsync();
        QuickStatusBanner = Settings.UpdateStatusText;
    }

    [RelayCommand]
    public void FoldIn() => Collapse();

    [RelayCommand]
    public void QuitApp() => QuitRequested?.Invoke();

    [RelayCommand]
    public void ToggleMute()
    {
        IsMuted = !IsMuted;
        QuickStatusBanner = IsMuted ? "Audio muted" : $"Volume {(int)VolumeLevel}%";
    }

    // Music Commands (wired to real Windows GSMTC)
    [RelayCommand]
    public async Task TogglePlayPauseAsync()
    {
        if (_mediaSessionProvider is not null)
        {
            await _mediaSessionProvider.TogglePlayPauseAsync();
        }
    }

    [RelayCommand]
    public async Task NextTrackAsync()
    {
        if (_mediaSessionProvider is not null)
        {
            await _mediaSessionProvider.NextAsync();
        }
    }

    [RelayCommand]
    public async Task PreviousTrackAsync()
    {
        if (_mediaSessionProvider is not null)
        {
            await _mediaSessionProvider.PreviousAsync();
        }
    }

    // Focus & Modes Commands
    [RelayCommand]
    public void StartPauseFocus()
    {
        if (FocusRemainingSeconds <= 0)
        {
            FocusRemainingSeconds = FocusDurationMinutes * 60;
        }

        IsFocusRunning = !IsFocusRunning;
        HomeFocusSubtitle = IsFocusRunning ? "Focusing..." : "Focus, paused";
        UpdateFocusDisplays();
    }

    [RelayCommand]
    public void ResetFocus()
    {
        IsFocusRunning = false;
        FocusRemainingSeconds = FocusDurationMinutes * 60;
        HomeFocusSubtitle = "Focus, ready";
        UpdateFocusDisplays();
    }

    [RelayCommand]
    public void SetFocusMinutes(string? minutesText)
    {
        if (!int.TryParse(minutesText, CultureInfo.InvariantCulture, out int minutes) || minutes <= 0)
        {
            return;
        }

        IsFocusRunning = false;
        FocusDurationMinutes = minutes;
        FocusRemainingSeconds = minutes * 60;
        HomeFocusSubtitle = "Focus, ready";
        UpdateFocusDisplays();
    }

    [RelayCommand]
    public void SelectFocusMode(string? mode)
    {
        if (string.IsNullOrWhiteSpace(mode))
        {
            return;
        }

        ActiveFocusMode = mode;
        int minutes = mode switch
        {
            "Work" => 50,
            "Study" => 25,
            "Sleep" => 45,
            "Game" => 60,
            _ => 25
        };

        SetFocusMinutes(minutes.ToString(CultureInfo.InvariantCulture));
    }

    private void UpdateFocusDisplays()
    {
        FocusFormattedRemaining = FormatMinSec(FocusRemainingSeconds);
        UpdateFocusDoneAt();
    }

    private void UpdateFocusDoneAt()
    {
        var doneAt = _timeProvider.GetLocalNow().AddSeconds(FocusRemainingSeconds);
        FocusDoneAtText = $"Done at {doneAt.ToString("h:mm tt", CultureInfo.InvariantCulture)}";
    }

    // Tray Commands
    [RelayCommand]
    public void BrowseTrayFiles() => OpenTrayFilePickerRequested?.Invoke();

    [RelayCommand]
    public void RequestPhoneDrop() => TrayStatusText = "Local phone drop ready on your LAN — drag files or browse.";

    public void AddTrayFiles(IEnumerable<string> filePaths)
    {
        foreach (string path in filePaths)
        {
            if (string.IsNullOrWhiteSpace(path))
            {
                continue;
            }

            string name = Path.GetFileName(path);
            string sizeLabel = File.Exists(path) ? FormatFileSize(new FileInfo(path).Length) : "File";
            TrayFiles.Insert(0, new TrayFileItem(name, path, sizeLabel));
        }

        TrayStatusText = TrayFiles.Count == 0
            ? "They wait here until you drag them out. Click to open."
            : $"{TrayFiles.Count} file(s) staged in tray.";
    }

    [RelayCommand]
    public void RemoveTrayFile(TrayFileItem? item)
    {
        if (item is not null)
        {
            TrayFiles.Remove(item);
            TrayStatusText = TrayFiles.Count == 0
                ? "They wait here until you drag them out. Click to open."
                : $"{TrayFiles.Count} file(s) staged in tray.";
        }
    }

    [RelayCommand]
    public void ClearTrayFiles()
    {
        TrayFiles.Clear();
        TrayStatusText = "Tray cleared.";
    }

    // Clipboard Commands
    [RelayCommand]
    public void CaptureClipboard() => CaptureClipboardRequested?.Invoke();

    public void AddCapturedClipboardText(string text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return;
        }

        string trimmed = text.Trim();
        string preview = trimmed.Length > 58 ? string.Concat(trimmed.AsSpan(0, 58), "...") : trimmed;
        ClipboardItems.Insert(0, new ClipItem("TEXT", preview.ReplaceLineEndings(" "), trimmed, "NOW"));
        while (ClipboardItems.Count > 12)
        {
            ClipboardItems.RemoveAt(ClipboardItems.Count - 1);
        }
    }

    [RelayCommand]
    public void CopyClip(ClipItem? item)
    {
        if (item is not null)
        {
            CopyTextToClipboardRequested?.Invoke(item.FullText);
            QuickStatusBanner = "Copied clip to clipboard";
        }
    }

    [RelayCommand]
    public void ClearClips() => ClipboardItems.Clear();

    // Note Checklist Commands
    [RelayCommand]
    public void ToggleChecklistItem(NoteChecklistItem? item)
    {
        if (item is null)
        {
            return;
        }

        string[] lines = NoteText.Split('\n');
        if (item.LineIndex < 0 || item.LineIndex >= lines.Length)
        {
            return;
        }

        string line = lines[item.LineIndex];
        lines[item.LineIndex] = item.IsChecked
            ? line.Replace("[x] ", "[ ] ", StringComparison.OrdinalIgnoreCase)
            : line.Replace("[ ] ", "[x] ", StringComparison.Ordinal);

        NoteText = string.Join('\n', lines);
    }

    private void RebuildChecklist(string text)
    {
        ChecklistItems.Clear();
        if (string.IsNullOrEmpty(text))
        {
            return;
        }

        string[] lines = text.Split('\n');
        for (int i = 0; i < lines.Length; i++)
        {
            string trimmed = lines[i].TrimStart();
            if (trimmed.StartsWith("[ ] ", StringComparison.Ordinal))
            {
                ChecklistItems.Add(new NoteChecklistItem(i, trimmed[4..], false));
            }
            else if (trimmed.StartsWith("[x] ", StringComparison.OrdinalIgnoreCase))
            {
                ChecklistItems.Add(new NoteChecklistItem(i, trimmed[4..], true));
            }
        }
    }

    // Agenda Commands
    [RelayCommand]
    public void SetAgendaView(string? mode)
    {
        if (!string.IsNullOrWhiteSpace(mode))
        {
            AgendaViewMode = mode;
        }
    }

    [RelayCommand]
    public void ToggleAddAgenda() => IsAddingAgendaEvent = !IsAddingAgendaEvent;

    [RelayCommand]
    public void AddAgendaEvent()
    {
        if (string.IsNullOrWhiteSpace(NewAgendaTitle))
        {
            return;
        }

        string time = string.IsNullOrWhiteSpace(NewAgendaTime) ? "15:00" : NewAgendaTime.Trim();
        AgendaEvents.Add(new AgendaEventItem(time, NewAgendaTitle.Trim()));
        NewAgendaTitle = string.Empty;
        IsAddingAgendaEvent = false;
        AgendaHeaderText = $"{AgendaEvents.Count} planned";
    }

    [RelayCommand]
    public void RemoveAgendaEvent(AgendaEventItem? item)
    {
        if (item is not null)
        {
            AgendaEvents.Remove(item);
            AgendaHeaderText = AgendaEvents.Count == 0 ? "Nothing planned" : $"{AgendaEvents.Count} planned";
        }
    }

    // Chat / Google Commands
    [RelayCommand]
    public void ConnectGoogle() => Settings.ToggleGoogleConnection();

    [RelayCommand]
    public void SendChatPrompt()
    {
        if (string.IsNullOrWhiteSpace(ChatPromptText))
        {
            return;
        }

        string prompt = ChatPromptText.Trim();
        ChatPromptText = string.Empty;
        ChatReplyText = $"Robo: Ready to help with \"{prompt}\". Connect Claude Code or Codex in Settings for live agent sessions.";
    }

    // Notification Alerts & Call Control Commands
    [RelayCommand]
    public async Task RequestNotificationAccessAsync()
    {
        if (_notificationProvider is null)
        {
            return;
        }

        var status = await _notificationProvider.RequestAccessAndStartAsync();
        NotificationAccessLabel = status switch
        {
            NotificationAccessStatus.Allowed => "Live Windows notifications active",
            NotificationAccessStatus.Denied => "Notification permission denied in Windows Settings",
            NotificationAccessStatus.Unsupported => "Notification listener unavailable",
            NotificationAccessStatus.Unknown => throw new NotImplementedException(),
            _ => "Enable Windows notification access"
        };
        RefreshNotificationList();
    }

    [RelayCommand]
    public async Task DismissNotificationAsync(NotificationAlertItem? item)
    {
        if (item is not null && _notificationProvider is not null)
        {
            await _notificationProvider.DismissNotificationAsync(item.Id);
        }
        else if (item is not null)
        {
            Notifications.Remove(item);
            HasNotifications = Notifications.Count > 0;
            UnreadNotificationCount = Notifications.Count;
        }
    }

    [RelayCommand]
    public async Task ClearAllNotificationsAsync()
    {
        if (_notificationProvider is not null)
        {
            await _notificationProvider.ClearAllAsync();
        }
        else
        {
            Notifications.Clear();
            HasNotifications = false;
            UnreadNotificationCount = 0;
        }
    }

    [RelayCommand]
    public async Task ToggleCallMicAsync()
    {
        if (_callControlProvider is not null)
        {
            await _callControlProvider.ToggleMicMuteAsync();
        }
        else
        {
            IsCallMicMuted = !IsCallMicMuted;
        }
    }

    [RelayCommand]
    public async Task ToggleCallSpeakerAsync()
    {
        if (_callControlProvider is not null)
        {
            await _callControlProvider.ToggleSpeakerMuteAsync();
        }
        else
        {
            IsCallSpeakerMuted = !IsCallSpeakerMuted;
        }
    }

    [RelayCommand]
    public async Task FocusCallWindowAsync()
    {
        if (_callControlProvider is not null)
        {
            await _callControlProvider.FocusCallWindowAsync();
        }
    }

    [RelayCommand]
    public async Task EndCallAsync()
    {
        if (_callControlProvider is not null)
        {
            await _callControlProvider.EndCallAsync();
        }
        else
        {
            ApplyCallSnapshot(CallSessionSnapshot.None);
        }
    }

    private void OnNotificationReceived(NotificationAlertItem item)
    {
        if (Dispatcher.UIThread is not null && !Dispatcher.UIThread.CheckAccess())
        {
            Dispatcher.UIThread.Post(() => ApplyIncomingNotification(item));
            return;
        }

        ApplyIncomingNotification(item);
    }

    private void OnNotificationsChanged()
    {
        if (Dispatcher.UIThread is not null && !Dispatcher.UIThread.CheckAccess())
        {
            Dispatcher.UIThread.Post(RefreshNotificationList);
            return;
        }

        RefreshNotificationList();
    }

    public void ApplyIncomingNotification(NotificationAlertItem item)
    {
        ArgumentNullException.ThrowIfNull(item);
        LatestNotificationBanner = $"{item.AppName} · {item.Title}";
        _peekExpiresAt = _timeProvider.GetLocalNow().AddSeconds(4.5);
        IsNotificationPeekVisible = true;
        RefreshNotificationList();
    }

    private void RefreshNotificationList()
    {
        if (_notificationProvider is null)
        {
            return;
        }

        Notifications.Clear();
        foreach (var n in _notificationProvider.CurrentNotifications)
        {
            Notifications.Add(n);
        }

        HasNotifications = Notifications.Count > 0;
        UnreadNotificationCount = Notifications.Count;
        if (Notifications.Count > 0 && !IsNotificationPeekVisible)
        {
            LatestNotificationBanner = $"{Notifications[0].AppName} · {Notifications[0].Title}";
        }
        else if (Notifications.Count == 0)
        {
            LatestNotificationBanner = "No new Windows notifications";
        }
    }

    private void OnCallStateChanged(CallSessionSnapshot snapshot)
    {
        if (Dispatcher.UIThread is not null && !Dispatcher.UIThread.CheckAccess())
        {
            Dispatcher.UIThread.Post(() => ApplyCallSnapshot(snapshot));
            return;
        }

        ApplyCallSnapshot(snapshot);
    }

    public void ApplyCallSnapshot(CallSessionSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        IsInCall = snapshot.IsInCall;
        CallAppName = snapshot.AppName;
        IsCallMicMuted = snapshot.IsMicMuted;
        IsCallSpeakerMuted = snapshot.IsSpeakerMuted;
        _callStartedAt = snapshot.StartedAt;

        if (!snapshot.IsInCall)
        {
            CallDurationText = "00:00";
        }
        else if (snapshot.StartedAt is { } started)
        {
            int elapsed = Math.Max(0, (int)(_timeProvider.GetLocalNow() - started).TotalSeconds);
            CallDurationText = FormatMinSec(elapsed);
        }
    }

    [RelayCommand]
    public async Task ConnectClaudeDirectAsync()
    {
        Settings.InstallClaudeHook();
        SyncClaudeStatusText();
        await Task.CompletedTask;
    }

    [RelayCommand]
    public async Task TestAiBridgeAsync() => await Settings.TestAgentHandshakeAsync();

    [RelayCommand]
    public void SelectAiAgentTab(string? tab)
    {
        if (string.IsNullOrWhiteSpace(tab))
        {
            return;
        }

        SelectedAiAgentTab = tab;
        RefreshSelectedAiAgentCard();
    }

    [RelayCommand]
    public void OpenAiStatusCard()
    {
        if (IsAiBridgeConnected || IsDeveloperActive || HasPendingAgentApproval || Settings.IsClaudeCodeEnabled || Settings.IsCodexEnabled)
        {
            SelectModule("claude");
            return;
        }

        OpenSettings("Connections");
    }

    private void SyncClaudeStatusText()
    {
        IsAiBridgeConnected = IsDeveloperActive
            || HasPendingAgentApproval
            || _agentSessions.Count > 0
            || Settings.IsClaudeCodeEnabled
            || Settings.IsCodexEnabled
            || AgentHookInstaller.IsClaudeHookInstalled()
            || AgentHookInstaller.IsCodexMcpInstalled();

        RefreshSelectedAiAgentCard();
    }

    private void RefreshSelectedAiAgentCard()
    {
        if (SelectedAiAgentTab is "Antigravity" or "Claude" or "Codex")
        {
            if (_agentSessions.TryGetValue(SelectedAiAgentTab, out var known))
            {
                ClaudeModuleHeader = known.AgentName;
                ClaudeCodeStatusTitle = $"{known.AgentName} · {known.Status}";
                ClaudeCodeStatusSubtitle = known.CurrentTask;
                return;
            }

            switch (SelectedAiAgentTab)
            {
                case "Antigravity":
                    ClaudeModuleHeader = "Antigravity IDE";
                    bool agyConfigured = File.Exists(AgentHookInstaller.GetAntigravityMcpPath());
                    ClaudeCodeStatusTitle = agyConfigured ? "Antigravity IDE · Ready" : "Antigravity IDE · Not wired";
                    ClaudeCodeStatusSubtitle = agyConfigured
                        ? "Live transcript & MCP watcher active · Waiting for turn..."
                        : "Click Connect to wire Antigravity MCP & live watcher.";
                    break;
                case "Codex":
                    ClaudeModuleHeader = "Codex CLI";
                    bool codexConfigured = Settings.IsCodexEnabled || AgentHookInstaller.IsCodexMcpInstalled();
                    ClaudeCodeStatusTitle = codexConfigured ? "Codex · Ready" : "Codex · Not wired";
                    ClaudeCodeStatusSubtitle = codexConfigured
                        ? "Codex MCP (~/.codex/config.toml) & WAL watcher active."
                        : "Click Connect to wire ~/.codex/config.toml.";
                    break;
                default:
                    ClaudeModuleHeader = "Claude Code";
                    bool claudeConfigured = Settings.IsClaudeCodeEnabled && AgentHookInstaller.IsClaudeHookInstalled();
                    ClaudeCodeStatusTitle = claudeConfigured ? "Claude Code · Ready" : "Claude Code · Not wired";
                    ClaudeCodeStatusSubtitle = claudeConfigured
                        ? Settings.ClaudeBridgeStatusText
                        : "Click Connect to wire ~/.claude/settings.json hooks.";
                    break;
            }

            return;
        }

        if (!IsDeveloperActive && _agentSessions.Count > 0)
        {
            var latest = _agentSessions.Values.OrderByDescending(s => s.UpdatedAt).First();
            ClaudeModuleHeader = latest.AgentName;
            ClaudeCodeStatusTitle = $"{latest.AgentName} · {latest.Status}";
            ClaudeCodeStatusSubtitle = latest.CurrentTask;
            return;
        }

        if (IsAiBridgeConnected)
        {
            ClaudeModuleHeader = "AI Bridge";
            ClaudeCodeStatusTitle = "AI Bridge connected · Listening";
            ClaudeCodeStatusSubtitle = "Antigravity IDE · Claude Code · Codex";
            if (!IsDeveloperActive)
            {
                HomeAiTitle = "AI Ready";
                HomeAiSubtitle = "Antigravity · Claude · Codex";
            }
        }
        else
        {
            ClaudeModuleHeader = "AI Bridge";
            ClaudeCodeStatusTitle = "Connect Antigravity, Claude Code & Codex";
            ClaudeCodeStatusSubtitle = "Working, thinking, or approvals: NOXdock shows it live.";
            HomeAiTitle = "Connect";
            HomeAiSubtitle = "in Settings";
        }
    }

    [RelayCommand]
    public async Task ApproveAgentRequestAsync() => await RespondToAgentAsync("allow", null);

    [RelayCommand]
    public async Task DenyAgentRequestAsync() => await RespondToAgentAsync("deny", null);

    [RelayCommand]
    public async Task SelectAgentOptionAsync(string? option) => await RespondToAgentAsync("allow", option);

    private async Task RespondToAgentAsync(string decision, string? replyText)
    {
        string reqId = PendingApprovalRequestId;
        HasPendingAgentApproval = false;
        HasPendingApprovalOptions = false;
        PendingApprovalOptions.Clear();
        PendingApprovalRequestId = string.Empty;
        IsDeveloperActive = false;

        if (_developerActivityProvider is not null && !string.IsNullOrWhiteSpace(reqId))
        {
            await _developerActivityProvider.RespondToApprovalAsync(reqId, decision, replyText);
        }
    }

    private void OnDeveloperSessionUpdated(DeveloperAgentSession session)
    {
        void Apply()
        {
            string shortAgent = session.AgentName.StartsWith("Antigravity", StringComparison.OrdinalIgnoreCase)
                ? "Antigravity"
                : session.AgentName.StartsWith("Claude", StringComparison.OrdinalIgnoreCase)
                    ? "Claude"
                    : session.AgentName.StartsWith("Codex", StringComparison.OrdinalIgnoreCase)
                        ? "Codex"
                        : session.AgentName;

            if (shortAgent is "Antigravity" or "Claude" or "Codex")
            {
                _agentSessions[shortAgent] = session;
                IsAiBridgeConnected = true;
            }

            if (string.Equals(SelectedAiAgentTab, shortAgent, StringComparison.OrdinalIgnoreCase)
                || (SelectedAiAgentTab == "Auto" && shortAgent is "Antigravity" or "Claude" or "Codex"))
            {
                ClaudeModuleHeader = session.AgentName;
                ClaudeCodeStatusTitle = $"{session.AgentName} · {session.Status}";
                ClaudeCodeStatusSubtitle = session.CurrentTask;
            }
            else if (SelectedAiAgentTab == "Auto" && session.Status == "Idle")
            {
                RefreshSelectedAiAgentCard();
            }

            bool isWorking = session.Status.Contains("Working", StringComparison.OrdinalIgnoreCase)
                || session.Status.Contains("Thinking", StringComparison.OrdinalIgnoreCase)
                || session.Status.Contains("Running", StringComparison.OrdinalIgnoreCase)
                || session.Status.Contains("Responding", StringComparison.OrdinalIgnoreCase)
                || session.Status.Contains("tokens", StringComparison.OrdinalIgnoreCase);

            DeveloperNotchAgentLabel = shortAgent;
            DeveloperNotchStatusLabel = CompactNotchStatus(session.Status);

            if (isWorking)
            {
                _developerActiveExpiresAt = _timeProvider.GetLocalNow().AddSeconds(30);
                IsDeveloperActive = true;
                HomeAiTitle = shortAgent;
                HomeAiSubtitle = DeveloperNotchStatusLabel;
            }
            else if (session.Status.Contains("Done", StringComparison.OrdinalIgnoreCase))
            {
                _developerActiveExpiresAt = _timeProvider.GetLocalNow().AddSeconds(4);
                IsDeveloperActive = true;
                HomeAiTitle = shortAgent;
                HomeAiSubtitle = DeveloperNotchStatusLabel;
            }
            else if (!HasPendingAgentApproval)
            {
                IsDeveloperActive = false;
                HomeAiTitle = IsAiBridgeConnected || Settings.IsClaudeCodeEnabled || Settings.IsCodexEnabled ? "AI Ready" : "Connect";
                HomeAiSubtitle = IsAiBridgeConnected ? "Antigravity · Claude · Codex" : session.Status;
            }
        }

        if (Dispatcher.UIThread is not null && !Dispatcher.UIThread.CheckAccess())
        {
            Dispatcher.UIThread.Post(Apply);
            return;
        }

        Apply();
    }

    private static string CompactNotchStatus(string status) =>
        string.IsNullOrWhiteSpace(status)
            ? "Working..."
            : status.Contains("Thinking", StringComparison.OrdinalIgnoreCase)
                ? "Thinking..."
                : status.StartsWith("Running ", StringComparison.OrdinalIgnoreCase)
                    ? (status.Length > 18 ? status[..18] + "..." : status)
                    : (status.Length > 16 ? status[..16] + "..." : status);

    private void OnDeveloperApprovalRequested(DeveloperApprovalRequest req)
    {
        void Apply()
        {
            PendingApprovalRequestId = req.RequestId;
            PendingApprovalAgent = req.AgentName;
            PendingApprovalSummary = req.Summary;
            PendingApprovalOptions.Clear();
            if (req.Options is { Count: > 0 })
            {
                foreach (string opt in req.Options.Take(4))
                {
                    PendingApprovalOptions.Add(opt);
                }
            }

            HasPendingApprovalOptions = PendingApprovalOptions.Count > 0;
            HasPendingAgentApproval = true;
            DeveloperNotchAgentLabel = req.AgentName.StartsWith("Claude", StringComparison.OrdinalIgnoreCase) ? "Claude" : req.AgentName;
            DeveloperNotchStatusLabel = "Needs input!";
            _developerActiveExpiresAt = _timeProvider.GetLocalNow().AddSeconds(25);
            IsDeveloperActive = true;
            HomeAiTitle = DeveloperNotchAgentLabel;
            HomeAiSubtitle = "Needs input!";
            LatestNotificationBanner = $"{req.AgentName}: {req.Summary}";
            _peekExpiresAt = _timeProvider.GetLocalNow().AddSeconds(10);
            IsNotificationPeekVisible = true;

            // Auto-pop open directly to the Claude module so the user immediately sees the question/options.
            SelectModule("claude");
        }

        if (Dispatcher.UIThread is not null && !Dispatcher.UIThread.CheckAccess())
        {
            Dispatcher.UIThread.Post(Apply);
            return;
        }

        Apply();
    }

    public void UpdateEyeTracking(double normalizedX, double normalizedY)
    {
        double targetX = Math.Clamp(normalizedX, -1.0, 1.0) * 5.0;
        double targetY = Math.Clamp(normalizedY, -1.0, 1.0) * 2.5;
        EyeOffsetX = (EyeOffsetX * 0.65) + (targetX * 0.35);
        EyeOffsetY = (EyeOffsetY * 0.65) + (targetY * 0.35);
    }

    [RelayCommand]
    public static void OpenTrayFile(TrayFileItem? item)
    {
        if (item is null || !File.Exists(item.FullPath))
        {
            return;
        }

        try
        {
            Process.Start(new ProcessStartInfo(item.FullPath) { UseShellExecute = true });
        }
        catch (Exception)
        {
        }
    }

    private static string FormatMinSec(int totalSeconds)
    {
        int mins = totalSeconds / 60;
        int secs = totalSeconds % 60;
        return string.Create(CultureInfo.InvariantCulture, $"{mins}:{secs:D2}");
    }

    private static string FormatFileSize(long bytes) => bytes switch
    {
        < 1024 => $"{bytes} B",
        < 1024 * 1024 => $"{bytes / 1024.0:F1} KB",
        _ => $"{bytes / (1024.0 * 1024.0):F1} MB"
    };

    public void LoadStateFromDisk()
    {
        var dto = AtomicJsonFileStore.Load<PersistedStateDto>(GetStateFilePath());
        if (dto is null)
        {
            return;
        }

        if (dto.TrayFilePaths is { Count: > 0 })
        {
            AddTrayFiles(dto.TrayFilePaths.Where(File.Exists));
        }

        if (!string.IsNullOrEmpty(dto.NoteText))
        {
            NoteText = dto.NoteText;
        }

        if (dto.FocusDurationMinutes > 0)
        {
            SetFocusMinutes(dto.FocusDurationMinutes.ToString(CultureInfo.InvariantCulture));
        }

        if (!string.IsNullOrWhiteSpace(dto.ActiveFocusMode))
        {
            ActiveFocusMode = dto.ActiveFocusMode;
        }

        if (dto.AgendaEvents is { Count: > 0 })
        {
            AgendaEvents.Clear();
            foreach (var ev in dto.AgendaEvents)
            {
                AgendaEvents.Add(new AgendaEventItem(ev.TimeLabel, ev.Title));
            }

            AgendaHeaderText = $"{AgendaEvents.Count} planned";
        }
    }

    public void SaveStateToDisk()
    {
        try
        {
            var dto = new PersistedStateDto(
                SchemaVersion: 1,
                TrayFilePaths: [.. TrayFiles.Select(f => f.FullPath)],
                NoteText: NoteText,
                FocusDurationMinutes: FocusDurationMinutes,
                ActiveFocusMode: ActiveFocusMode,
                AgendaEvents: [.. AgendaEvents.Select(a => new PersistedAgendaEvent(a.TimeLabel, a.Title))]);

            AtomicJsonFileStore.SaveAtomic(GetStateFilePath(), dto);
        }
        catch (Exception)
        {
        }
    }

    private static string GetStateFilePath() =>
        Path.Combine(AtomicJsonFileStore.GetAppDataDirectory(), "state.json");

    private sealed record PersistedAgendaEvent(string TimeLabel, string Title);

    private sealed record PersistedStateDto(
        int SchemaVersion,
        List<string>? TrayFilePaths,
        string? NoteText,
        int FocusDurationMinutes,
        string? ActiveFocusMode,
        List<PersistedAgendaEvent>? AgendaEvents);
}
