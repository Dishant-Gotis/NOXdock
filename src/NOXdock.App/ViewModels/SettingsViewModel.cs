using System.ComponentModel;
using System.Reflection;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using NOXdock.Core.Updates;
using NOXdock.Infrastructure.Developers;
using NOXdock.Infrastructure.Persistence;

namespace NOXdock.App.ViewModels;

/// <summary>
/// ViewModel backing the dedicated NOXdock Settings window and live island preferences.
/// </summary>
public sealed partial class SettingsViewModel(IAppUpdateService? updateService = null) : ObservableObject
{
    public const int CurrentSchemaVersion = 1;
    private readonly IAppUpdateService? _updateService = updateService;
    private UpdateCheckResult? _pendingUpdate;
    private bool _persistenceEnabled;
    private bool _isLoading;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ActiveSectionDisplayTitle))]
    [NotifyPropertyChangedFor(nameof(IsHomeSectionVisible))]
    [NotifyPropertyChangedFor(nameof(IsConnectionsSectionVisible))]
    [NotifyPropertyChangedFor(nameof(IsAiSectionVisible))]
    [NotifyPropertyChangedFor(nameof(IsAppsSectionVisible))]
    [NotifyPropertyChangedFor(nameof(IsRoboSectionVisible))]
    [NotifyPropertyChangedFor(nameof(IsAccountSectionVisible))]
    [NotifyPropertyChangedFor(nameof(IsGeneralSectionVisible))]
    [NotifyPropertyChangedFor(nameof(IsNotificationsSectionVisible))]
    [NotifyPropertyChangedFor(nameof(IsIslandSectionVisible))]
    [NotifyPropertyChangedFor(nameof(IsFocusGuardSectionVisible))]
    [NotifyPropertyChangedFor(nameof(IsNewsSectionVisible))]
    [NotifyPropertyChangedFor(nameof(IsSupportSectionVisible))]
    [NotifyPropertyChangedFor(nameof(IsNavHome))]
    [NotifyPropertyChangedFor(nameof(IsNavConnections))]
    [NotifyPropertyChangedFor(nameof(IsNavApps))]
    [NotifyPropertyChangedFor(nameof(IsNavIsland))]
    [NotifyPropertyChangedFor(nameof(IsNavGeneral))]
    [NotifyPropertyChangedFor(nameof(IsNavDiagnostics))]
    public partial string ActiveSection { get; set; } = "Home";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsHomeSectionVisible))]
    [NotifyPropertyChangedFor(nameof(IsConnectionsSectionVisible))]
    [NotifyPropertyChangedFor(nameof(IsAiSectionVisible))]
    [NotifyPropertyChangedFor(nameof(IsAppsSectionVisible))]
    [NotifyPropertyChangedFor(nameof(IsRoboSectionVisible))]
    [NotifyPropertyChangedFor(nameof(IsAccountSectionVisible))]
    [NotifyPropertyChangedFor(nameof(IsGeneralSectionVisible))]
    [NotifyPropertyChangedFor(nameof(IsNotificationsSectionVisible))]
    [NotifyPropertyChangedFor(nameof(IsIslandSectionVisible))]
    [NotifyPropertyChangedFor(nameof(IsFocusGuardSectionVisible))]
    [NotifyPropertyChangedFor(nameof(IsNewsSectionVisible))]
    [NotifyPropertyChangedFor(nameof(IsSupportSectionVisible))]
    [NotifyPropertyChangedFor(nameof(IsNavHome))]
    [NotifyPropertyChangedFor(nameof(IsNavConnections))]
    [NotifyPropertyChangedFor(nameof(IsNavApps))]
    [NotifyPropertyChangedFor(nameof(IsNavIsland))]
    [NotifyPropertyChangedFor(nameof(IsNavGeneral))]
    [NotifyPropertyChangedFor(nameof(IsNavDiagnostics))]
    public partial string SearchQuery { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string UserGreeting { get; set; } = $"Good {(DateTime.Now.Hour < 12 ? "morning" : DateTime.Now.Hour < 17 ? "afternoon" : "evening")}, {Environment.UserName}";

    public string ActiveSectionDisplayTitle => ActiveSection switch
    {
        "Apps" => "Modules",
        "Support NOXdock" => "Diagnostics",
        _ => ActiveSection,
    };

    // Sidebar active indicators (hidden while search filter is active)
    public bool IsNavHome => IsNavSelected("Home");
    public bool IsNavConnections => IsNavSelected("Connections", "AI & Chat");
    public bool IsNavApps => IsNavSelected("Apps");
    public bool IsNavIsland => IsNavSelected("Island", "Robo", "Wardrobe");
    public bool IsNavGeneral => IsNavSelected("General");
    public bool IsNavDiagnostics => IsNavSelected("Support NOXdock", "Diagnostics");

    // Section visibility (supports sidebar navigation + live search filtering)
    public bool IsHomeSectionVisible => MatchesSection("Home", "home greeting tasks robo overview updates version");
    public bool IsConnectionsSectionVisible => MatchesSection("Connections", "connections google calendar mail claude codex ai chat bridge hooks mcp antigravity", "AI & Chat");
    public bool IsAiSectionVisible => MatchesSection("AI & Chat", "ai chat claude codex bridge hooks mcp");
    public bool IsAppsSectionVisible => MatchesSection("Apps", "apps modules music focus tray clips note agenda mail");
    public bool IsRoboSectionVisible => MatchesSection("Robo", "robo wardrobe eyes notch resting", "Wardrobe");
    public bool IsAccountSectionVisible => MatchesSection("Account", "account local profile user");
    public bool IsGeneralSectionVisible => MatchesSection("General", "general language game mode shortcuts speed performance animations confetti notifications");
    public bool IsNotificationsSectionVisible => MatchesSection("Notifications", "notifications peek banners alerts");
    public bool IsIslandSectionVisible => MatchesSection("Island", "island size style attached floating material black glass transparent see-through hover click clock weather lyrics volume robo eyes resting notch left right", "Robo");
    public bool IsFocusGuardSectionVisible => MatchesSection("Focus guard", "focus guard timer pomodoro");
    public bool IsNewsSectionVisible => MatchesSection("News", "news changelog release version updates");
    public bool IsSupportSectionVisible => MatchesSection("Support NOXdock", "support diagnostics logs settings path version updates release reset", "Diagnostics");

    // Connections
    [ObservableProperty]
    public partial bool IsGoogleConnected { get; set; }

    [ObservableProperty]
    public partial bool IsClaudeCodeEnabled { get; set; }

    [ObservableProperty]
    public partial bool IsCodexEnabled { get; set; }

    // General & Shortcuts
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsLanguageEnglish))]
    [NotifyPropertyChangedFor(nameof(IsLanguageDeutsch))]
    [NotifyPropertyChangedFor(nameof(IsLanguageFrench))]
    public partial string SelectedLanguage { get; set; } = "English";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsSpeedFast))]
    [NotifyPropertyChangedFor(nameof(IsSpeedNormal))]
    [NotifyPropertyChangedFor(nameof(IsSpeedSlow))]
    public partial string SpeedMode { get; set; } = "Normal";

    [ObservableProperty]
    public partial string PerformanceMode { get; set; } = "Automatic";

    [ObservableProperty]
    public partial bool GameModeEnabled { get; set; }

    [ObservableProperty]
    public partial bool AppAnimationsEnabled { get; set; } = true;

    [ObservableProperty]
    public partial bool ConfettiEnabled { get; set; } = true;

    [ObservableProperty]
    public partial string HotkeyToggle { get; set; } = "Ctrl + Alt + T";

    [ObservableProperty]
    public partial string HotkeyTuck { get; set; } = "Ctrl + Alt + H";

    // Island Look & Behaviour
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsIslandSizeCompact))]
    [NotifyPropertyChangedFor(nameof(IsIslandSizeNormal))]
    [NotifyPropertyChangedFor(nameof(IsIslandSizeLarge))]
    public partial string IslandSize { get; set; } = "Normal";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsIslandStyleAttached))]
    [NotifyPropertyChangedFor(nameof(IsIslandStyleFloating))]
    public partial string IslandStyle { get; set; } = "Attached";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsIslandMaterialBlack))]
    [NotifyPropertyChangedFor(nameof(IsIslandMaterialColourGlass))]
    public partial string IslandMaterial { get; set; } = "Black";

    [ObservableProperty]
    public partial double SeeThroughPercent { get; set; }

    [ObservableProperty]
    public partial bool MusicColourEnabled { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsOpenOnClick))]
    public partial bool OpenOnHover { get; set; } = true;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsLeftOfRoboNothing))]
    [NotifyPropertyChangedFor(nameof(IsLeftOfRoboTime))]
    [NotifyPropertyChangedFor(nameof(IsLeftOfRoboMedia))]
    public partial string LeftOfRobo { get; set; } = "Nothing";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsRightOfRoboNothing))]
    [NotifyPropertyChangedFor(nameof(IsRightOfRoboBattery))]
    [NotifyPropertyChangedFor(nameof(IsRightOfRoboWaveform))]
    public partial string RightOfRobo { get; set; } = "Nothing";

    [ObservableProperty]
    public partial bool ShowRobosEyes { get; set; } = true;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsClockAutomatic))]
    [NotifyPropertyChangedFor(nameof(IsClock12Hour))]
    [NotifyPropertyChangedFor(nameof(IsClock24Hour))]
    public partial string ClockFormat { get; set; } = "Automatic";

    public bool IsLanguageEnglish => string.Equals(SelectedLanguage, "English", StringComparison.OrdinalIgnoreCase);
    public bool IsLanguageDeutsch => string.Equals(SelectedLanguage, "Deutsch", StringComparison.OrdinalIgnoreCase);
    public bool IsLanguageFrench => string.Equals(SelectedLanguage, "Français", StringComparison.OrdinalIgnoreCase);
    public bool IsSpeedFast => string.Equals(SpeedMode, "Fast", StringComparison.OrdinalIgnoreCase);
    public bool IsSpeedNormal => string.Equals(SpeedMode, "Normal", StringComparison.OrdinalIgnoreCase);
    public bool IsSpeedSlow => string.Equals(SpeedMode, "Slow", StringComparison.OrdinalIgnoreCase);
    public bool IsIslandSizeCompact => string.Equals(IslandSize, "Compact", StringComparison.OrdinalIgnoreCase);
    public bool IsIslandSizeNormal => string.Equals(IslandSize, "Normal", StringComparison.OrdinalIgnoreCase);
    public bool IsIslandSizeLarge => string.Equals(IslandSize, "Large", StringComparison.OrdinalIgnoreCase);
    public bool IsIslandStyleAttached => string.Equals(IslandStyle, "Attached", StringComparison.OrdinalIgnoreCase);
    public bool IsIslandStyleFloating => string.Equals(IslandStyle, "Floating", StringComparison.OrdinalIgnoreCase);
    public bool IsIslandMaterialBlack => string.Equals(IslandMaterial, "Black", StringComparison.OrdinalIgnoreCase);
    public bool IsIslandMaterialColourGlass => string.Equals(IslandMaterial, "Colour glass", StringComparison.OrdinalIgnoreCase);
    public bool IsOpenOnClick => !OpenOnHover;
    public bool IsLeftOfRoboNothing => string.Equals(LeftOfRobo, "Nothing", StringComparison.OrdinalIgnoreCase);
    public bool IsLeftOfRoboTime => string.Equals(LeftOfRobo, "Time", StringComparison.OrdinalIgnoreCase);
    public bool IsLeftOfRoboMedia => string.Equals(LeftOfRobo, "Media", StringComparison.OrdinalIgnoreCase);
    public bool IsRightOfRoboNothing => string.Equals(RightOfRobo, "Nothing", StringComparison.OrdinalIgnoreCase);
    public bool IsRightOfRoboBattery => string.Equals(RightOfRobo, "Battery", StringComparison.OrdinalIgnoreCase);
    public bool IsRightOfRoboWaveform => string.Equals(RightOfRobo, "Waveform", StringComparison.OrdinalIgnoreCase);
    public bool IsClockAutomatic => string.Equals(ClockFormat, "Automatic", StringComparison.OrdinalIgnoreCase);
    public bool IsClock12Hour => string.Equals(ClockFormat, "12-hour", StringComparison.OrdinalIgnoreCase);
    public bool IsClock24Hour => string.Equals(ClockFormat, "24-hour", StringComparison.OrdinalIgnoreCase);

    [ObservableProperty]
    public partial bool LyricsEnabled { get; set; }

    [ObservableProperty]
    public partial bool WordByWordEnabled { get; set; }

    [ObservableProperty]
    public partial bool VolumeBarEnabled { get; set; }

    [ObservableProperty]
    public partial bool ShowWifiAndBluetooth { get; set; } = true;

    [ObservableProperty]
    public partial string WeatherCity { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string CalendarIcsUrl { get; set; } = string.Empty;

    // Module Visibility
    [ObservableProperty]
    public partial bool ShowMusicModule { get; set; } = true;

    [ObservableProperty]
    public partial bool ShowFocusModule { get; set; } = true;

    [ObservableProperty]
    public partial bool ShowTrayModule { get; set; } = true;

    [ObservableProperty]
    public partial bool ShowClipsModule { get; set; } = true;

    [ObservableProperty]
    public partial bool ShowNoteModule { get; set; } = true;

    [ObservableProperty]
    public partial bool ShowAgendaModule { get; set; } = true;

    [ObservableProperty]
    public partial bool ShowMailModule { get; set; } = true;

    [ObservableProperty]
    public partial string StatusBanner { get; set; } = string.Empty;

    [ObservableProperty]
    public partial int TasksDoneCount { get; set; }

    [ObservableProperty]
    public partial bool IsUpdateAvailable { get; set; }

    [ObservableProperty]
    public partial bool IsCheckingForUpdate { get; set; }

    [ObservableProperty]
    public partial bool IsDownloadingUpdate { get; set; }

    [ObservableProperty]
    public partial int UpdateProgressPercent { get; set; }

    [ObservableProperty]
    public partial string UpdateStatusText { get; set; } = "Click Check for Updates to check GitHub Releases.";

    [ObservableProperty]
    public partial string LatestAvailableVersion { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string NotchUpdateLabel { get; set; } = "Update";

    [ObservableProperty]
    public partial string ClaudeBridgeStatusText { get; set; } = "Hook not installed (~/.claude/settings.json)";

    [ObservableProperty]
    public partial string AntigravityBridgeStatusText { get; set; } = "Not wired (~/.gemini/antigravity/mcp_config.json)";

    [ObservableProperty]
    public partial bool IsAnyAiBridgeConfigured { get; set; }

    [ObservableProperty]
    public partial string HomeAiCardTitle { get; set; } = "Connect your AI";

    [ObservableProperty]
    public partial string HomeAiCardSubtitle { get; set; } = "Turn on Antigravity, Claude Code or Codex in Connections.";

    [ObservableProperty]
    public partial string HomeAiActionLabel { get; set; } = "Connect";

    public static string AppVersionText =>
        Assembly.GetExecutingAssembly().GetName().Version is { } v
            ? $"v{v.Major}.{v.Minor}.{v.Build}"
            : "v0.1.1";

    public static string SettingsFilePath => GetSettingsFilePath();

    public static string StateFilePath => Path.Combine(AtomicJsonFileStore.GetAppDataDirectory(), "state.json");

    public static string LogFilePath => Path.Combine(AtomicJsonFileStore.GetAppDataDirectory(), "logs", "noxdock.log");

    private bool IsNavSelected(string primary, params string[] aliases)
    {
        if (!string.IsNullOrWhiteSpace(SearchQuery))
        {
            return false;
        }

        if (string.Equals(ActiveSection, primary, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        foreach (string alias in aliases)
        {
            if (string.Equals(ActiveSection, alias, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    private bool MatchesSection(string sectionName, string keywords, string? aliasSection = null)
    {
        return !string.IsNullOrWhiteSpace(SearchQuery)
            ? keywords.Contains(SearchQuery.Trim(), StringComparison.OrdinalIgnoreCase)
            : string.Equals(ActiveSection, sectionName, StringComparison.OrdinalIgnoreCase)
            || (aliasSection is not null && string.Equals(ActiveSection, aliasSection, StringComparison.OrdinalIgnoreCase));
    }

    [RelayCommand]
    public void SelectSection(string? section)
    {
        if (!string.IsNullOrWhiteSpace(section))
        {
            SearchQuery = string.Empty;
            ActiveSection = section;
        }
    }

    [RelayCommand]
    public void ToggleGoogleConnection()
    {
        IsGoogleConnected = !IsGoogleConnected;
        StatusBanner = IsGoogleConnected
            ? "Google Calendar & Mail connected (local preview)."
            : "Google account disconnected.";
    }

    [RelayCommand]
    public void ToggleClaudeCode() => IsClaudeCodeEnabled = !IsClaudeCodeEnabled;

    partial void OnIsClaudeCodeEnabledChanged(bool value)
    {
        if (_isLoading)
        {
            if (value && !AgentHookInstaller.IsClaudeHookInstalled())
            {
                _ = AgentHookInstaller.InstallClaudeHook();
                _ = AgentHookInstaller.InstallAntigravityMcp();
            }

            RefreshClaudeBridgeStatus();
            return;
        }

        if (value)
        {
            bool installed = AgentHookInstaller.InstallClaudeHook();
            _ = AgentHookInstaller.InstallAntigravityMcp();
            ClaudeBridgeStatusText = installed
                ? "Claude Code & Antigravity hooks installed · Live"
                : "Claude Code bridge listening on Named Pipe";
            StatusBanner = ClaudeBridgeStatusText;
        }
        else
        {
            AgentHookInstaller.RemoveClaudeHook();
            ClaudeBridgeStatusText = "Claude Code hook removed";
            StatusBanner = ClaudeBridgeStatusText;
        }

        RefreshClaudeBridgeStatus();
    }

    partial void OnIsCodexEnabledChanged(bool value)
    {
        if (_isLoading)
        {
            if (value && !AgentHookInstaller.IsCodexMcpInstalled())
            {
                _ = AgentHookInstaller.InstallCodexMcp();
            }

            RefreshClaudeBridgeStatus();
            return;
        }

        if (value)
        {
            bool installed = AgentHookInstaller.InstallCodexMcp();
            StatusBanner = installed
                ? "Codex MCP server installed in ~/.codex/config.toml."
                : "Codex bridge enabled.";
        }
        else
        {
            AgentHookInstaller.RemoveCodexMcp();
            StatusBanner = "Codex MCP bridge removed.";
        }

        RefreshClaudeBridgeStatus();
    }

    [RelayCommand]
    public void InstallClaudeHook()
    {
        bool installed = AgentHookInstaller.InstallClaudeHook();
        _ = AgentHookInstaller.InstallAntigravityMcp();
        _ = AgentHookInstaller.InstallCodexMcp();
        IsClaudeCodeEnabled = true;
        IsCodexEnabled = true;
        RefreshClaudeBridgeStatus();
        ClaudeBridgeStatusText = installed
            ? "Claude Code (~/.claude), Codex & Antigravity wired ✓"
            : "Could not write ~/.claude/settings.json";
        StatusBanner = ClaudeBridgeStatusText;
    }

    [RelayCommand]
    public async Task TestAgentHandshakeAsync()
    {
        StatusBanner = "Sending test approval request to NOXdock notch...";
        var decision = await NamedPipeDeveloperBridge.SendBridgeRequestAsync(
            null,
            "approval",
            "Claude Code",
            "Test connection: Allow NOXdock handshake?");
        StatusBanner = $"Handshake result: {decision.Decision}" + (string.IsNullOrWhiteSpace(decision.ReplyText) ? string.Empty : $" ({decision.ReplyText})");
    }

    private void RefreshClaudeBridgeStatus()
    {
        bool claudeHook = AgentHookInstaller.IsClaudeHookInstalled();
        bool agyMcp = File.Exists(AgentHookInstaller.GetAntigravityMcpPath());
        bool codexMcp = AgentHookInstaller.IsCodexMcpInstalled();

        ClaudeBridgeStatusText = claudeHook
            ? "Claude Code hook installed (~/.claude/settings.json) · Pipe ready"
            : IsClaudeCodeEnabled
                ? "Named Pipe listening (click Install Hook to wire ~/.claude/settings.json)"
                : "Hook not installed (~/.claude/settings.json)";

        AntigravityBridgeStatusText = agyMcp
            ? "MCP & live transcript watcher active ✓"
            : "Not wired (~/.gemini/antigravity/mcp_config.json)";

        IsAnyAiBridgeConfigured = IsClaudeCodeEnabled || IsCodexEnabled || claudeHook || agyMcp || codexMcp;
        HomeAiCardTitle = IsAnyAiBridgeConfigured ? "AI Bridge Connected ✓" : "Connect your AI";
        HomeAiCardSubtitle = IsAnyAiBridgeConfigured
            ? "Antigravity IDE, Claude Code & Codex are wired and listening."
            : "Turn on Antigravity, Claude Code or Codex in Connections.";
        HomeAiActionLabel = IsAnyAiBridgeConfigured ? "Manage" : "Connect";
    }

    [RelayCommand]
    public void ToggleCodex()
    {
        IsCodexEnabled = !IsCodexEnabled;
        StatusBanner = IsCodexEnabled
            ? "Codex CLI bridge enabled."
            : "Codex CLI bridge disabled.";
    }

    [RelayCommand]
    public void SelectLanguage(string? language)
    {
        if (!string.IsNullOrWhiteSpace(language))
        {
            SelectedLanguage = language;
            StatusBanner = $"Language set to {language}.";
        }
    }

    [RelayCommand]
    public void SetSpeedMode(string? mode)
    {
        if (!string.IsNullOrWhiteSpace(mode))
        {
            SpeedMode = mode;
        }
    }

    [RelayCommand]
    public void SetPerformanceMode(string? mode)
    {
        if (!string.IsNullOrWhiteSpace(mode))
        {
            PerformanceMode = mode;
        }
    }

    [RelayCommand]
    public void SetIslandSize(string? size)
    {
        if (!string.IsNullOrWhiteSpace(size))
        {
            IslandSize = size;
            StatusBanner = $"Island size set to {size}.";
        }
    }

    [RelayCommand]
    public void SetIslandStyle(string? style)
    {
        if (!string.IsNullOrWhiteSpace(style))
        {
            IslandStyle = style;
            StatusBanner = $"Island style set to {style}.";
        }
    }

    [RelayCommand]
    public void SetIslandMaterial(string? material)
    {
        if (!string.IsNullOrWhiteSpace(material))
        {
            IslandMaterial = material;
            StatusBanner = $"Island material set to {material}.";
        }
    }

    [RelayCommand]
    public void SetOpenTrigger(string? trigger)
    {
        if (!string.IsNullOrWhiteSpace(trigger))
        {
            OpenOnHover = trigger == "OnHover";
        }
    }

    [RelayCommand]
    public void SetClockFormat(string? format)
    {
        if (!string.IsNullOrWhiteSpace(format))
        {
            ClockFormat = format;
        }
    }

    [RelayCommand]
    public void SetLeftOfRobo(string? chip)
    {
        if (!string.IsNullOrWhiteSpace(chip))
        {
            LeftOfRobo = chip;
        }
    }

    [RelayCommand]
    public void SetRightOfRobo(string? chip)
    {
        if (!string.IsNullOrWhiteSpace(chip))
        {
            RightOfRobo = chip;
        }
    }

    [RelayCommand]
    public void SaveWeatherCity()
    {
        StatusBanner = string.IsNullOrWhiteSpace(WeatherCity)
            ? "Weather city cleared."
            : $"Weather city saved: {WeatherCity.Trim()}";
    }

    [RelayCommand]
    public void SaveCalendarUrl()
    {
        StatusBanner = string.IsNullOrWhiteSpace(CalendarIcsUrl)
            ? "Calendar iCal URL cleared."
            : "Calendar iCal feed saved.";
    }

    [RelayCommand]
    public void ResetShortcuts()
    {
        HotkeyToggle = "Ctrl + Alt + T";
        HotkeyTuck = "Ctrl + Alt + H";
        StatusBanner = "Keyboard shortcuts restored to defaults.";
    }

    [RelayCommand]
    public async Task CheckForUpdatesAsync()
    {
        if (_updateService is null || IsCheckingForUpdate)
        {
            UpdateStatusText = $"Running {AppVersionText}.";
            return;
        }

        IsCheckingForUpdate = true;
        UpdateStatusText = "Checking GitHub Releases...";
        try
        {
            var result = await _updateService.CheckForUpdateAsync(AppVersionText);
            ApplyUpdateCheckResult(result);
            StatusBanner = UpdateStatusText;
        }
        finally
        {
            IsCheckingForUpdate = false;
        }
    }

    public async Task<bool> CheckForUpdatesSilentlyAsync()
    {
        if (_updateService is null || IsCheckingForUpdate)
        {
            return false;
        }

        try
        {
            var result = await _updateService.CheckForUpdateAsync(AppVersionText);
            if (result.UpdateAvailable)
            {
                ApplyUpdateCheckResult(result);
                return true;
            }
        }
        catch (Exception)
        {
        }

        return false;
    }

    private void ApplyUpdateCheckResult(UpdateCheckResult result)
    {
        _pendingUpdate = result;
        IsUpdateAvailable = result.UpdateAvailable;
        LatestAvailableVersion = result.UpdateAvailable ? result.LatestVersion : string.Empty;
        NotchUpdateLabel = result.UpdateAvailable ? $"Update {result.LatestVersion}" : "Update";
        UpdateStatusText = result.UpdateAvailable
            ? $"Update {result.LatestVersion} available (you have {result.CurrentVersion})."
            : $"NOXdock {result.CurrentVersion} is up to date.";
    }

    [RelayCommand]
    public async Task InstallUpdateAsync()
    {
        if (_updateService is null || _pendingUpdate is null || !_pendingUpdate.UpdateAvailable || IsDownloadingUpdate)
        {
            return;
        }

        IsDownloadingUpdate = true;
        UpdateProgressPercent = 0;
        NotchUpdateLabel = "Updating...";
        UpdateStatusText = $"Downloading {_pendingUpdate.LatestVersion}...";
        try
        {
            var progress = new Progress<int>(pct =>
            {
                UpdateProgressPercent = pct;
                NotchUpdateLabel = $"Updating {pct}%";
                UpdateStatusText = $"Downloading {_pendingUpdate.LatestVersion}... {pct}%";
            });
            bool launched = await _updateService.DownloadAndLaunchUpdateAsync(_pendingUpdate, progress);
            if (launched)
            {
                UpdateProgressPercent = 100;
            }

            NotchUpdateLabel = launched ? "Installing..." : $"Update {_pendingUpdate.LatestVersion}";
            UpdateStatusText = launched
                ? "Updater launched — installing update..."
                : "Could not download update from GitHub Releases.";
        }
        finally
        {
            IsDownloadingUpdate = false;
        }
    }

    [RelayCommand]
    public void ResetAllSettings()
    {
        _isLoading = true;
        try
        {
            SelectedLanguage = "English";
            SpeedMode = "Normal";
            PerformanceMode = "Automatic";
            GameModeEnabled = false;
            AppAnimationsEnabled = true;
            ConfettiEnabled = true;
            HotkeyToggle = "Ctrl + Alt + T";
            HotkeyTuck = "Ctrl + Alt + H";
            IslandSize = "Normal";
            IslandStyle = "Attached";
            IslandMaterial = "Black";
            SeeThroughPercent = 0;
            MusicColourEnabled = false;
            OpenOnHover = true;
            LeftOfRobo = "Nothing";
            RightOfRobo = "Nothing";
            ShowRobosEyes = true;
            ClockFormat = "Automatic";
            LyricsEnabled = false;
            WordByWordEnabled = false;
            VolumeBarEnabled = false;
            ShowWifiAndBluetooth = true;
            ShowMusicModule = true;
            ShowFocusModule = true;
            ShowTrayModule = true;
            ShowClipsModule = true;
            ShowNoteModule = true;
            ShowAgendaModule = true;
            ShowMailModule = true;
        }
        finally
        {
            _isLoading = false;
        }

        if (_persistenceEnabled)
        {
            SaveToDisk();
        }

        StatusBanner = "All settings reset to defaults.";
    }

    public void LoadFromDisk()
    {
        _persistenceEnabled = true;
        var dto = AtomicJsonFileStore.Load<PersistedSettingsDto>(GetSettingsFilePath());
        if (dto is null)
        {
            return;
        }

        try
        {
            _isLoading = true;
            SelectedLanguage = dto.SelectedLanguage ?? SelectedLanguage;
            SpeedMode = dto.SpeedMode ?? SpeedMode;
            PerformanceMode = dto.PerformanceMode ?? PerformanceMode;
            GameModeEnabled = dto.GameModeEnabled;
            AppAnimationsEnabled = dto.AppAnimationsEnabled;
            ConfettiEnabled = dto.ConfettiEnabled;
            HotkeyToggle = dto.HotkeyToggle ?? HotkeyToggle;
            HotkeyTuck = dto.HotkeyTuck ?? HotkeyTuck;
            IslandSize = dto.IslandSize ?? IslandSize;
            IslandStyle = dto.IslandStyle ?? IslandStyle;
            IslandMaterial = dto.IslandMaterial ?? IslandMaterial;
            SeeThroughPercent = Math.Clamp(dto.SeeThroughPercent, 0, 80);
            MusicColourEnabled = dto.MusicColourEnabled;
            OpenOnHover = dto.OpenOnHover;
            LeftOfRobo = dto.LeftOfRobo ?? LeftOfRobo;
            RightOfRobo = dto.RightOfRobo ?? RightOfRobo;
            ShowRobosEyes = dto.ShowRobosEyes;
            ClockFormat = dto.ClockFormat ?? ClockFormat;
            LyricsEnabled = dto.LyricsEnabled;
            WordByWordEnabled = dto.WordByWordEnabled;
            VolumeBarEnabled = dto.VolumeBarEnabled;
            ShowWifiAndBluetooth = dto.ShowWifiAndBluetooth;
            WeatherCity = dto.WeatherCity ?? string.Empty;
            CalendarIcsUrl = dto.CalendarIcsUrl ?? string.Empty;
            IsClaudeCodeEnabled = dto.IsClaudeCodeEnabled;
            IsCodexEnabled = dto.IsCodexEnabled;
            IsGoogleConnected = dto.IsGoogleConnected;
            ShowMusicModule = dto.ShowMusicModule;
            ShowFocusModule = dto.ShowFocusModule;
            ShowTrayModule = dto.ShowTrayModule;
            ShowClipsModule = dto.ShowClipsModule;
            ShowNoteModule = dto.ShowNoteModule;
            ShowAgendaModule = dto.ShowAgendaModule;
            ShowMailModule = dto.ShowMailModule;
            TasksDoneCount = dto.TasksDoneCount;
            RefreshClaudeBridgeStatus();
        }
        finally
        {
            _isLoading = false;
        }
    }

    protected override void OnPropertyChanged(PropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);

        if (_persistenceEnabled
            && !_isLoading
            && e.PropertyName is not nameof(ActiveSection)
                and not nameof(ActiveSectionDisplayTitle)
                and not nameof(SearchQuery)
                and not nameof(IsNavHome)
                and not nameof(IsNavConnections)
                and not nameof(IsNavApps)
                and not nameof(IsNavIsland)
                and not nameof(IsNavGeneral)
                and not nameof(IsNavDiagnostics)
                and not nameof(StatusBanner)
                and not nameof(IsUpdateAvailable)
                and not nameof(IsCheckingForUpdate)
                and not nameof(IsDownloadingUpdate)
                and not nameof(UpdateProgressPercent)
                and not nameof(UpdateStatusText)
                and not nameof(LatestAvailableVersion)
                and not nameof(NotchUpdateLabel)
                and not nameof(ClaudeBridgeStatusText)
                and not nameof(AntigravityBridgeStatusText)
                and not nameof(IsAnyAiBridgeConfigured)
                and not nameof(HomeAiCardTitle)
                and not nameof(HomeAiCardSubtitle)
                and not nameof(HomeAiActionLabel))
        {
            SaveToDisk();
        }
    }

    private void SaveToDisk()
    {
        try
        {
            var dto = new PersistedSettingsDto(
                CurrentSchemaVersion,
                SelectedLanguage,
                SpeedMode,
                PerformanceMode,
                GameModeEnabled,
                AppAnimationsEnabled,
                ConfettiEnabled,
                HotkeyToggle,
                HotkeyTuck,
                IslandSize,
                IslandStyle,
                IslandMaterial,
                SeeThroughPercent,
                MusicColourEnabled,
                OpenOnHover,
                LeftOfRobo,
                RightOfRobo,
                ShowRobosEyes,
                ClockFormat,
                LyricsEnabled,
                WordByWordEnabled,
                VolumeBarEnabled,
                ShowWifiAndBluetooth,
                WeatherCity,
                CalendarIcsUrl,
                IsClaudeCodeEnabled,
                IsCodexEnabled,
                IsGoogleConnected,
                ShowMusicModule,
                ShowFocusModule,
                ShowTrayModule,
                ShowClipsModule,
                ShowNoteModule,
                ShowAgendaModule,
                ShowMailModule,
                TasksDoneCount);

            AtomicJsonFileStore.SaveAtomic(GetSettingsFilePath(), dto);
        }
        catch (Exception)
        {
        }
    }

    private static string GetSettingsFilePath() =>
        Path.Combine(AtomicJsonFileStore.GetAppDataDirectory(), "settings.json");

    private sealed record PersistedSettingsDto(
        int SchemaVersion,
        string? SelectedLanguage,
        string? SpeedMode,
        string? PerformanceMode,
        bool GameModeEnabled,
        bool AppAnimationsEnabled,
        bool ConfettiEnabled,
        string? HotkeyToggle,
        string? HotkeyTuck,
        string? IslandSize,
        string? IslandStyle,
        string? IslandMaterial,
        double SeeThroughPercent,
        bool MusicColourEnabled,
        bool OpenOnHover,
        string? LeftOfRobo,
        string? RightOfRobo,
        bool ShowRobosEyes,
        string? ClockFormat,
        bool LyricsEnabled,
        bool WordByWordEnabled,
        bool VolumeBarEnabled,
        bool ShowWifiAndBluetooth,
        string? WeatherCity,
        string? CalendarIcsUrl,
        bool IsClaudeCodeEnabled,
        bool IsCodexEnabled,
        bool IsGoogleConnected,
        bool ShowMusicModule = true,
        bool ShowFocusModule = true,
        bool ShowTrayModule = true,
        bool ShowClipsModule = true,
        bool ShowNoteModule = true,
        bool ShowAgendaModule = true,
        bool ShowMailModule = true,
        int TasksDoneCount = 0);
}
