using System.Globalization;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using NOXdock.Core.Shell;

namespace NOXdock.App.ViewModels;

/// <summary>
/// Root ViewModel driving the Dynamic Island shell state, clock, and module navigation.
/// </summary>
public sealed partial class MainWindowViewModel : ObservableObject
{
    private readonly TimeProvider _timeProvider;
    private readonly DispatcherTimer? _clockTimer;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsExpanded))]
    public partial IslandShellState ShellState { get; set; } = IslandShellState.Collapsed;

    public bool IsExpanded => ShellState != IslandShellState.Collapsed;

    [ObservableProperty]
    public partial bool IsPinned { get; set; }

    [ObservableProperty]
    public partial string ActiveModuleId { get; set; } = "home";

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

    public MainWindowViewModel()
        : this(TimeProvider.System)
    {
    }

    public MainWindowViewModel(TimeProvider? timeProvider)
    {
        _timeProvider = timeProvider ?? TimeProvider.System;
        UpdateClock();

        if (Dispatcher.UIThread is not null)
        {
            _clockTimer = new DispatcherTimer(TimeSpan.FromSeconds(1), DispatcherPriority.Normal, (_, _) => UpdateClock());
            _clockTimer.Start();
        }
    }

    public void UpdateClock()
    {
        var now = _timeProvider.GetLocalNow();
        FormattedTime = now.ToString("h:mm", CultureInfo.InvariantCulture);
        FormattedAmPm = now.ToString("tt", CultureInfo.InvariantCulture);
        FormattedDate = now.ToString("ddd d MMM", CultureInfo.InvariantCulture).ToUpperInvariant();
    }

    [RelayCommand]
    public void Expand()
    {
        ShellState = IslandShellState.ExpandedHome;
        StatusSummary = "Shell state: ExpandedHome";
    }

    [RelayCommand]
    public void Collapse()
    {
        ShellState = IslandShellState.Collapsed;
        StatusSummary = "Shell state: Collapsed";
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

        ActiveModuleId = moduleId;
        ShellState = moduleId == "home" ? IslandShellState.ExpandedHome : IslandShellState.ExpandedModule;
        StatusSummary = $"Module active: {moduleId}";
    }
}
