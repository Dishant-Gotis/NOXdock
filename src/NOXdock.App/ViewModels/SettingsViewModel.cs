using System.ComponentModel;
using System.Text.Json;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace NOXdock.App.ViewModels;

/// <summary>
/// ViewModel backing the dedicated NOXdock Settings window and live island preferences.
/// </summary>
public sealed partial class SettingsViewModel : ObservableObject
{
    private static readonly JsonSerializerOptions _jsonOptions = new() { WriteIndented = true };
    private bool _persistenceEnabled;
    private bool _isLoading;
    [ObservableProperty]
    public partial string ActiveSection { get; set; } = "Home";

    [ObservableProperty]
    public partial string SearchQuery { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string UserGreeting { get; set; } = $"Good {(DateTime.Now.Hour < 12 ? "morning" : DateTime.Now.Hour < 17 ? "afternoon" : "evening")}, {Environment.UserName}";

    // Connections
    [ObservableProperty]
    public partial bool IsGoogleConnected { get; set; }

    [ObservableProperty]
    public partial bool IsClaudeCodeEnabled { get; set; }

    [ObservableProperty]
    public partial bool IsCodexEnabled { get; set; }

    // General
    [ObservableProperty]
    public partial string SelectedLanguage { get; set; } = "English";

    [ObservableProperty]
    public partial string SpeedMode { get; set; } = "Normal";

    [ObservableProperty]
    public partial string PerformanceMode { get; set; } = "Automatic";

    [ObservableProperty]
    public partial bool GameModeEnabled { get; set; }

    [ObservableProperty]
    public partial bool AppAnimationsEnabled { get; set; } = true;

    [ObservableProperty]
    public partial bool ConfettiEnabled { get; set; } = true;

    // Island Look & Behaviour
    [ObservableProperty]
    public partial string IslandSize { get; set; } = "Normal";

    [ObservableProperty]
    public partial string IslandStyle { get; set; } = "Attached";

    [ObservableProperty]
    public partial string IslandMaterial { get; set; } = "Black";

    [ObservableProperty]
    public partial double SeeThroughPercent { get; set; }

    [ObservableProperty]
    public partial bool MusicColourEnabled { get; set; }

    [ObservableProperty]
    public partial bool OpenOnHover { get; set; } = true;

    [ObservableProperty]
    public partial string LeftOfRobo { get; set; } = "Nothing";

    [ObservableProperty]
    public partial string RightOfRobo { get; set; } = "Nothing";

    [ObservableProperty]
    public partial bool ShowRobosEyes { get; set; } = true;

    [ObservableProperty]
    public partial string ClockFormat { get; set; } = "Automatic";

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

    [ObservableProperty]
    public partial string StatusBanner { get; set; } = string.Empty;

    [ObservableProperty]
    public partial int TasksDoneCount { get; set; }

    [RelayCommand]
    public void SelectSection(string? section)
    {
        if (!string.IsNullOrWhiteSpace(section))
        {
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
    public void ToggleClaudeCode()
    {
        IsClaudeCodeEnabled = !IsClaudeCodeEnabled;
        StatusBanner = IsClaudeCodeEnabled
            ? "Claude Code bridge enabled."
            : "Claude Code bridge disabled.";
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
        }
    }

    [RelayCommand]
    public void SetIslandStyle(string? style)
    {
        if (!string.IsNullOrWhiteSpace(style))
        {
            IslandStyle = style;
        }
    }

    [RelayCommand]
    public void SetIslandMaterial(string? material)
    {
        if (!string.IsNullOrWhiteSpace(material))
        {
            IslandMaterial = material;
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
    public void ResetShortcuts() => StatusBanner = "Keyboard shortcuts restored to defaults.";

    public void LoadFromDisk()
    {
        _persistenceEnabled = true;
        string path = GetSettingsFilePath();
        if (!File.Exists(path))
        {
            return;
        }

        try
        {
            _isLoading = true;
            string json = File.ReadAllText(path);
            var dto = JsonSerializer.Deserialize<PersistedSettingsDto>(json);
            if (dto is null)
            {
                return;
            }

            SelectedLanguage = dto.SelectedLanguage ?? SelectedLanguage;
            SpeedMode = dto.SpeedMode ?? SpeedMode;
            PerformanceMode = dto.PerformanceMode ?? PerformanceMode;
            GameModeEnabled = dto.GameModeEnabled;
            AppAnimationsEnabled = dto.AppAnimationsEnabled;
            ConfettiEnabled = dto.ConfettiEnabled;
            OpenOnHover = dto.OpenOnHover;
            ShowRobosEyes = dto.ShowRobosEyes;
            ClockFormat = dto.ClockFormat ?? ClockFormat;
            ShowWifiAndBluetooth = dto.ShowWifiAndBluetooth;
            WeatherCity = dto.WeatherCity ?? string.Empty;
            CalendarIcsUrl = dto.CalendarIcsUrl ?? string.Empty;
            IsClaudeCodeEnabled = dto.IsClaudeCodeEnabled;
            IsCodexEnabled = dto.IsCodexEnabled;
            IsGoogleConnected = dto.IsGoogleConnected;
        }
        catch (Exception)
        {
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
            && e.PropertyName is not nameof(ActiveSection) and not nameof(SearchQuery) and not nameof(StatusBanner))
        {
            SaveToDisk();
        }
    }

    private void SaveToDisk()
    {
        try
        {
            string path = GetSettingsFilePath();
            string? dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrWhiteSpace(dir))
            {
                Directory.CreateDirectory(dir);
            }

            var dto = new PersistedSettingsDto(
                SelectedLanguage,
                SpeedMode,
                PerformanceMode,
                GameModeEnabled,
                AppAnimationsEnabled,
                ConfettiEnabled,
                OpenOnHover,
                ShowRobosEyes,
                ClockFormat,
                ShowWifiAndBluetooth,
                WeatherCity,
                CalendarIcsUrl,
                IsClaudeCodeEnabled,
                IsCodexEnabled,
                IsGoogleConnected);

            File.WriteAllText(path, JsonSerializer.Serialize(dto, _jsonOptions));
        }
        catch (Exception)
        {
        }
    }

    private static string GetSettingsFilePath()
    {
        string appData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        return Path.Combine(appData, "NOXdock", "settings.json");
    }

    private sealed record PersistedSettingsDto(
        string? SelectedLanguage,
        string? SpeedMode,
        string? PerformanceMode,
        bool GameModeEnabled,
        bool AppAnimationsEnabled,
        bool ConfettiEnabled,
        bool OpenOnHover,
        bool ShowRobosEyes,
        string? ClockFormat,
        bool ShowWifiAndBluetooth,
        string? WeatherCity,
        string? CalendarIcsUrl,
        bool IsClaudeCodeEnabled,
        bool IsCodexEnabled,
        bool IsGoogleConnected);
}
