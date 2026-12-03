using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Input;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using NOXdock.App.ViewModels;
using NOXdock.Core.Shell;

namespace NOXdock.App.Views;

/// <summary>
/// Frameless top-screen Dynamic Island window supporting a unified morph transition
/// between the compact notch and the expanded dashboard.
/// </summary>
public sealed partial class MainWindow : Window
{
    public const double TuckedWidthDip = 140.0;
    public const double TuckedHeightDip = 7.0;
    public const double CollapsedWidthDip = 220.0;
    public const double CollapsedMediaWidthDip = 268.0;
    public const double CollapsedAiWidthDip = 300.0;
    public const double CollapsedHeightDip = 36.0;
    public const double ExpandedWidthDip = 620.0;
    public const double ExpandedHeightDip = 200.0;

    /// <summary>
    /// Expanded OS window bounds include headroom for spring overshoot without clipping.
    /// </summary>
    public const double ExpandedWindowWidthDip = 672.0;
    public const double ExpandedWindowHeightDip = 224.0;

    private const int HoverPollIntervalMs = 30;
    private const int HoverDwellThresholdMs = 240;
    private const double ProximityHalfWidthDip = 220.0;
    private const double ProximityBottomDip = 85.0;

    private readonly IWindowClickThroughService? _clickThroughService;
    private readonly IGlobalHotkeyService? _hotkeyService;
    private readonly IFullscreenDetector? _fullscreenDetector;
    private readonly DispatcherTimer _collapseDebounceTimer;
    private readonly DispatcherTimer _shrinkWindowTimer;
    private readonly DispatcherTimer _hoverPollTimer;
    private readonly DispatcherTimer _fullscreenPollTimer;
    private int _hoverDwellMs;
    private int _outsideDwellMs;
    private SettingsWindow? _settingsWindow;

    public MainWindowViewModel ViewModel => (MainWindowViewModel)DataContext!;

    public MainWindow()
        : this(new MainWindowViewModel(), null, null, null)
    {
    }

    public MainWindow(
        MainWindowViewModel viewModel,
        IWindowClickThroughService? clickThroughService = null,
        IGlobalHotkeyService? hotkeyService = null,
        IFullscreenDetector? fullscreenDetector = null)
    {
        InitializeComponent();
        DataContext = viewModel;
        _clickThroughService = clickThroughService;
        _hotkeyService = hotkeyService;
        _fullscreenDetector = fullscreenDetector;

        _collapseDebounceTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromMilliseconds(220)
        };
        _collapseDebounceTimer.Tick += OnCollapseDebounceTick;

        _shrinkWindowTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromMilliseconds(480)
        };
        _shrinkWindowTimer.Tick += OnShrinkWindowTick;

        _hoverPollTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromMilliseconds(HoverPollIntervalMs)
        };
        _hoverPollTimer.Tick += OnHoverPollTick;

        _fullscreenPollTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromSeconds(1)
        };
        _fullscreenPollTimer.Tick += OnFullscreenPollTick;

        viewModel.PropertyChanged += OnViewModelPropertyChanged;
        viewModel.Settings.PropertyChanged += OnSettingsPropertyChanged;
        viewModel.OpenSettingsRequested += OnOpenSettingsRequested;
        viewModel.QuitRequested += OnQuitRequested;
        viewModel.OpenTrayFilePickerRequested += OnOpenTrayFilePickerRequestedAsync;
        viewModel.CopyTextToClipboardRequested += OnCopyTextToClipboardRequestedAsync;
        viewModel.CaptureClipboardRequested += OnCaptureClipboardRequestedAsync;

        TrayDropZone.AddHandler(DragDrop.DropEvent, OnTrayFilesDropped);

        Loaded += (_, _) =>
        {
            _clickThroughService?.HideFromTaskSwitcher(GetNativeHandle());
            ApplyPersonalizationStyles();
            ApplyWindowBounds(isExpanded: ViewModel.IsExpanded);
            SyncClickThroughState();
            RegisterGlobalHotkeys();
            SyncFullscreenMonitor();
            Screens.Changed += OnScreensChanged;
        };
        Closed += (_, _) =>
        {
            Screens.Changed -= OnScreensChanged;
            _fullscreenPollTimer.Stop();
            _hotkeyService?.Dispose();
        };
        Deactivated += OnWindowDeactivated;
    }

    protected override void OnOpened(EventArgs e)
    {
        base.OnOpened(e);
        _clickThroughService?.HideFromTaskSwitcher(GetNativeHandle());
    }

    private void OnIslandPointerEntered(object? sender, PointerEventArgs e)
    {
        _collapseDebounceTimer.Stop();
        _shrinkWindowTimer.Stop();

        // When native click-through is active, deliberate 260ms hover-dwell in OnHoverPollTick handles expansion.
        if (_clickThroughService is not null && GetNativeHandle() != 0)
        {
            return;
        }

        if (ViewModel is { IsExpanded: false } vm && vm.Settings.OpenOnHover)
        {
            vm.Expand();
        }
    }

    private void OnHoverPollTick(object? sender, EventArgs e)
    {
        if (_clickThroughService is null)
        {
            _hoverDwellMs = 0;
            _outsideDwellMs = 0;
            _hoverPollTimer.Stop();
            return;
        }

        nint hwnd = GetNativeHandle();
        var screen = Screens.ScreenFromWindow(this) ?? Screens.Primary;
        if (hwnd == 0 || screen is null || !_clickThroughService.TryGetCursorScreenPosition(out int cx, out int cy))
        {
            return;
        }

        double scaling = RenderScaling > 0 ? RenderScaling : 1.0;
        int screenCenterX = screen.WorkingArea.X + (screen.WorkingArea.Width / 2);
        int floatingOffsetPx = string.Equals(ViewModel.Settings.IslandStyle, "Floating", StringComparison.OrdinalIgnoreCase)
            ? (int)Math.Round(8.0 * scaling)
            : 0;
        int screenTopY = screen.WorkingArea.Y + floatingOffsetPx;

        // Update Robo's eyes to follow the cursor smoothly.
        double normX = (cx - screenCenterX) / Math.Max(1.0, screen.WorkingArea.Width * 0.35);
        double normY = (cy - (screenTopY + (18.0 * scaling))) / Math.Max(1.0, screen.WorkingArea.Height * 0.35);
        ViewModel.UpdateEyeTracking(normX, normY);

        // When expanded & unpinned, reliably collapse if cursor leaves the expanded island bounds.
        if (ViewModel.IsExpanded)
        {
            _hoverDwellMs = 0;
            if (ViewModel.IsPinned || ViewModel.IsQuickMenuOpen || ViewModel.HasPendingAgentApproval)
            {
                _outsideDwellMs = 0;
                return;
            }

            int expandedHalfW = (int)Math.Round(((ExpandedWidthDip / 2.0) + 14.0) * scaling);
            int expandedBottom = (int)Math.Round((ExpandedHeightDip + 14.0) * scaling);
            bool insideExpanded = cx >= screenCenterX - expandedHalfW
                && cx <= screenCenterX + expandedHalfW
                && cy >= screen.WorkingArea.Y
                && cy <= screenTopY + expandedBottom;

            if (insideExpanded)
            {
                _outsideDwellMs = 0;
            }
            else
            {
                _outsideDwellMs += HoverPollIntervalMs;
                if (_outsideDwellMs >= 220)
                {
                    _outsideDwellMs = 0;
                    _collapseDebounceTimer.Stop();
                    ViewModel.Collapse();
                }
            }

            return;
        }

        _outsideDwellMs = 0;
        if (!ViewModel.Settings.OpenOnHover)
        {
            _hoverDwellMs = 0;
            _hoverPollTimer.Stop();
            return;
        }

        int stripHalfW = (int)Math.Round(TuckedWidthDip * scaling / 2.0);
        int stripH = (int)Math.Round(TuckedHeightDip * scaling);
        bool onTuckedStrip = cx >= screenCenterX - stripHalfW
            && cx <= screenCenterX + stripHalfW
            && cy >= screenTopY
            && cy <= screenTopY + stripH;

        int proxHalfW = (int)Math.Round(ProximityHalfWidthDip * scaling);
        int proxBottom = (int)Math.Round(ProximityBottomDip * scaling);
        bool inProximityRange = cx >= screenCenterX - proxHalfW
            && cx <= screenCenterX + proxHalfW
            && cy >= screenTopY
            && cy <= screenTopY + proxBottom;

        // If user is clicking or holding Alt, keep tucked out of the way.
        if (_clickThroughService.IsPrimaryMouseButtonDown() || _clickThroughService.IsAltKeyDown())
        {
            _hoverDwellMs = 0;
            ViewModel.IsHoveringNotch = false;
            ViewModel.IsCursorNearNotch = inProximityRange;
            return;
        }

        // 1. Cursor went all the way up onto the top-edge strip -> hover to open complete dashboard
        if (onTuckedStrip)
        {
            ViewModel.IsHoveringNotch = true;
            _hoverDwellMs += HoverPollIntervalMs;
            if (_hoverDwellMs >= HoverDwellThresholdMs)
            {
                _hoverDwellMs = 0;
                _outsideDwellMs = 0;
                _clickThroughService.SetClickThrough(hwnd, false);
                _shrinkWindowTimer.Stop();
                ApplyWindowBounds(isExpanded: true);
                Dispatcher.UIThread.Post(ViewModel.Expand, DispatcherPriority.Loaded);
            }

            return;
        }

        // 2. Cursor is in proximity range below/around the notch -> dodge into smallest 1st form
        _hoverDwellMs = 0;
        ViewModel.IsHoveringNotch = false;
        ViewModel.IsCursorNearNotch = inProximityRange;
    }

    private void OnSettingsPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(SettingsViewModel.OpenOnHover))
        {
            SyncClickThroughState();
        }
        else if (e.PropertyName is nameof(SettingsViewModel.HotkeyToggle) or nameof(SettingsViewModel.HotkeyTuck))
        {
            RegisterGlobalHotkeys();
        }
        else if (e.PropertyName == nameof(SettingsViewModel.GameModeEnabled))
        {
            SyncFullscreenMonitor();
        }
        else if (e.PropertyName is nameof(SettingsViewModel.IslandSize)
            or nameof(SettingsViewModel.IslandStyle)
            or nameof(SettingsViewModel.IslandMaterial)
            or nameof(SettingsViewModel.SeeThroughPercent)
            or nameof(SettingsViewModel.AppAnimationsEnabled))
        {
            ApplyPersonalizationStyles();
            ApplyWindowBounds(isExpanded: ViewModel.IsExpanded);
        }
    }

    private void RegisterGlobalHotkeys()
    {
        nint hwnd = GetNativeHandle();
        if (_hotkeyService is null || hwnd == 0)
        {
            return;
        }

        _hotkeyService.ToggleHotkeyPressed -= OnToggleHotkeyPressed;
        _hotkeyService.TuckHotkeyPressed -= OnTuckHotkeyPressed;
        _hotkeyService.ToggleHotkeyPressed += OnToggleHotkeyPressed;
        _hotkeyService.TuckHotkeyPressed += OnTuckHotkeyPressed;
        _hotkeyService.RegisterHotkeys(hwnd, ViewModel.Settings.HotkeyToggle, ViewModel.Settings.HotkeyTuck);
    }

    private void OnToggleHotkeyPressed() =>
        Dispatcher.UIThread.Post(ViewModel.ToggleExpanded);

    private void OnTuckHotkeyPressed() =>
        Dispatcher.UIThread.Post(() => ViewModel.IsCursorNearNotch = !ViewModel.IsCursorNearNotch);

    private void SyncFullscreenMonitor()
    {
        if (_fullscreenDetector is null)
        {
            return;
        }

        if (ViewModel.Settings.GameModeEnabled)
        {
            _fullscreenPollTimer.Start();
        }
        else
        {
            _fullscreenPollTimer.Stop();
            if (ViewModel.IsSuspended)
            {
                ViewModel.ResumeFromFullscreen();
                IsVisible = true;
            }
        }
    }

    private void OnFullscreenPollTick(object? sender, EventArgs e)
    {
        if (_fullscreenDetector is null || !ViewModel.Settings.GameModeEnabled)
        {
            return;
        }

        nint hwnd = GetNativeHandle();
        if (hwnd == 0)
        {
            return;
        }

        bool isFullscreen = _fullscreenDetector.IsForegroundFullscreen(hwnd);
        if (isFullscreen && !ViewModel.IsSuspended)
        {
            ViewModel.SuspendForFullscreen();
            IsVisible = false;
        }
        else if (!isFullscreen && ViewModel.IsSuspended)
        {
            IsVisible = true;
            ViewModel.ResumeFromFullscreen();
        }
    }

    private void OnScreensChanged(object? sender, EventArgs e) =>
        Dispatcher.UIThread.Post(() => ApplyWindowBounds(isExpanded: ViewModel.IsExpanded));

    private void ApplyPersonalizationStyles()
    {
        bool isFloating = string.Equals(ViewModel.Settings.IslandStyle, "Floating", StringComparison.OrdinalIgnoreCase);
        bool reducedMotion = !ViewModel.Settings.AppAnimationsEnabled;

        IslandContainer.Classes.Set("floating", isFloating);
        IslandContainer.Classes.Set("reduced-motion", reducedMotion);

        double clampedSeeThrough = Math.Clamp(ViewModel.Settings.SeeThroughPercent, 0, 80);
        IslandContainer.Opacity = 1.0 - (clampedSeeThrough / 100.0 * 0.70);
    }

    private async void OnTrayFilePointerPressedAsync(object? sender, PointerPressedEventArgs e)
    {
        if (sender is not Control { DataContext: TrayFileItem item } || !File.Exists(item.FullPath))
        {
            return;
        }

        if (e.ClickCount >= 2)
        {
            ViewModel.OpenTrayFileCommand.Execute(item);
            return;
        }

        var topLevel = GetTopLevel(this);
        if (topLevel?.StorageProvider is null)
        {
            return;
        }

        var storageFile = await topLevel.StorageProvider.TryGetFileFromPathAsync(item.FullPath);
        if (storageFile is null)
        {
            return;
        }

        var data = new DataTransfer();
        data.Add(DataTransferItem.CreateFile(storageFile));
        _ = await DragDrop.DoDragDropAsync(e, data, DragDropEffects.Copy);
    }

    private void SyncClickThroughState()
    {
        nint hwnd = GetNativeHandle();
        if (_clickThroughService is null || hwnd == 0)
        {
            return;
        }

        bool shouldClickThrough = !ViewModel.IsExpanded && ViewModel.Settings.OpenOnHover;
        _clickThroughService.SetClickThrough(hwnd, shouldClickThrough);

        if (shouldClickThrough || ViewModel.IsExpanded)
        {
            _hoverDwellMs = 0;
            _outsideDwellMs = 0;
            if (!_hoverPollTimer.IsEnabled)
            {
                _hoverPollTimer.Start();
            }
        }
        else
        {
            _hoverDwellMs = 0;
            _outsideDwellMs = 0;
            _hoverPollTimer.Stop();
        }
    }

    private nint GetNativeHandle() => TryGetPlatformHandle()?.Handle ?? 0;

    private void OnIslandPointerExited(object? sender, PointerEventArgs e)
    {
        if (ViewModel is { IsExpanded: true, IsPinned: false })
        {
            _collapseDebounceTimer.Stop();
            _collapseDebounceTimer.Start();
        }
    }

    private void OnIslandPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        _collapseDebounceTimer.Stop();
        _shrinkWindowTimer.Stop();

        if (ViewModel is { IsExpanded: false } vm)
        {
            vm.Expand();
        }
    }

    private void OnTrayDropZonePressed(object? sender, PointerPressedEventArgs e)
    {
        e.Handled = true;
        ViewModel.BrowseTrayFilesCommand.Execute(null);
    }

    private void OnTrayFilesDropped(object? sender, DragEventArgs e)
    {
        var files = e.DataTransfer.TryGetFiles();
        if (files is null)
        {
            return;
        }

        List<string> paths = [];
        foreach (var item in files)
        {
            string? localPath = item.TryGetLocalPath();
            if (!string.IsNullOrWhiteSpace(localPath))
            {
                paths.Add(localPath);
            }
        }

        if (paths.Count > 0)
        {
            ViewModel.AddTrayFiles(paths);
        }
    }

    private async void OnOpenTrayFilePickerRequestedAsync()
    {
        var topLevel = GetTopLevel(this);
        if (topLevel?.StorageProvider is null)
        {
            return;
        }

        var selected = await topLevel.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Add files to NOXdock Tray",
            AllowMultiple = true
        });

        List<string> paths = [];
        foreach (var file in selected)
        {
            string? localPath = file.TryGetLocalPath();
            if (!string.IsNullOrWhiteSpace(localPath))
            {
                paths.Add(localPath);
            }
        }

        if (paths.Count > 0)
        {
            ViewModel.AddTrayFiles(paths);
        }
    }

    private async void OnCopyTextToClipboardRequestedAsync(string text)
    {
        var clipboard = GetTopLevel(this)?.Clipboard;
        if (clipboard is not null)
        {
            var data = new DataTransfer();
            data.Add(DataTransferItem.CreateText(text));
            await clipboard.SetDataAsync(data);
        }
    }

    private async void OnCaptureClipboardRequestedAsync()
    {
        var clipboard = GetTopLevel(this)?.Clipboard;
        if (clipboard is null)
        {
            return;
        }

        using var data = await clipboard.TryGetDataAsync();
        string? text = data is null ? null : await data.TryGetTextAsync();
        if (!string.IsNullOrWhiteSpace(text))
        {
            ViewModel.AddCapturedClipboardText(text);
        }
    }

    private void OnOpenSettingsRequested(string section)
    {
        if (_settingsWindow is { IsVisible: true })
        {
            _settingsWindow.WindowState = WindowState.Normal;
            _settingsWindow.Activate();
            return;
        }

        _settingsWindow = new SettingsWindow(ViewModel.Settings);
        _settingsWindow.Closed += (_, _) => _settingsWindow = null;
        _settingsWindow.Show();
        _settingsWindow.Activate();
    }

    private static void OnQuitRequested()
    {
        if (Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            desktop.Shutdown();
        }
    }

    private void OnCollapseDebounceTick(object? sender, EventArgs e)
    {
        _collapseDebounceTimer.Stop();

        if (ViewModel is { IsExpanded: true, IsPinned: false } vm)
        {
            vm.Collapse();
        }
    }

    private void OnShrinkWindowTick(object? sender, EventArgs e)
    {
        _shrinkWindowTimer.Stop();

        if (ViewModel is { IsExpanded: false })
        {
            ApplyWindowBounds(isExpanded: false);
        }
    }

    private void OnWindowDeactivated(object? sender, EventArgs e)
    {
        _collapseDebounceTimer.Stop();

        if (ViewModel is { IsExpanded: true, IsPinned: false } vm)
        {
            vm.Collapse();
        }
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(MainWindowViewModel.IsExpanded) or nameof(MainWindowViewModel.ShellState))
        {
            UpdateLayoutForState();
        }
        else if (!ViewModel.IsExpanded
            && !_shrinkWindowTimer.IsEnabled
            && e.PropertyName is nameof(MainWindowViewModel.ShowNotchMedia) or nameof(MainWindowViewModel.ShowNotchDeveloper) or nameof(MainWindowViewModel.IsTucked))
        {
            _shrinkWindowTimer.Stop();
            ApplyWindowBounds(isExpanded: false);
        }
    }

    public void UpdateLayoutForState()
    {
        bool isExpanded = ViewModel?.IsExpanded ?? false;

        if (isExpanded)
        {
            // Expand the transparent OS window immediately so the inner IslandContainer can morph smoothly without clipping.
            _shrinkWindowTimer.Stop();
            SyncClickThroughState();
            ApplyWindowBounds(isExpanded: true);
        }
        else
        {
            // Keep the expanded transparent OS window alive until the 520ms collapse morph finishes, then shrink to notch size.
            _shrinkWindowTimer.Stop();
            _shrinkWindowTimer.Start();
            SyncClickThroughState();
        }
    }

    private void ApplyWindowBounds(bool isExpanded)
    {
        double sizeScale = ViewModel.Settings.IslandSize switch
        {
            "Compact" => 0.88,
            "Large" => 1.12,
            _ => 1.0
        };

        double targetWidth;
        double targetHeight;

        if (isExpanded)
        {
            targetWidth = ExpandedWindowWidthDip;
            targetHeight = ExpandedWindowHeightDip;
        }
        else if (ViewModel.IsTucked)
        {
            targetWidth = TuckedWidthDip;
            targetHeight = TuckedHeightDip;
        }
        else
        {
            double baseCollapsedW = ViewModel.ShowNotchDeveloper
                ? CollapsedAiWidthDip
                : ViewModel.ShowNotchMedia
                    ? CollapsedMediaWidthDip
                    : CollapsedWidthDip;
            targetWidth = Math.Round(baseCollapsedW * sizeScale);
            targetHeight = Math.Round(CollapsedHeightDip * sizeScale);
        }

        Width = targetWidth;
        Height = targetHeight;

        CenterAtScreenTop(targetWidth);

        nint hwnd = GetNativeHandle();
        if (_clickThroughService is not null && hwnd != 0)
        {
            if (!isExpanded && ViewModel.IsTucked)
            {
                double scaling = RenderScaling > 0 ? RenderScaling : 1.0;
                int regionW = Math.Max(1, (int)Math.Round(targetWidth * scaling));
                int regionH = Math.Max(1, (int)Math.Round(targetHeight * scaling));
                _clickThroughService.SetWindowRegion(hwnd, regionW, regionH);
            }
            else
            {
                _clickThroughService.SetWindowRegion(hwnd, 0, 0);
            }
        }
    }

    public void CenterAtScreenTop(double targetWidthDip)
    {
        var screen = Screens.ScreenFromWindow(this) ?? Screens.Primary;
        if (screen is null)
        {
            return;
        }

        double scaling = RenderScaling > 0 ? RenderScaling : 1.0;
        int widthPx = (int)Math.Round(targetWidthDip * scaling);
        int targetX = screen.WorkingArea.X + ((screen.WorkingArea.Width - widthPx) / 2);
        int floatingOffsetPx = string.Equals(ViewModel.Settings.IslandStyle, "Floating", StringComparison.OrdinalIgnoreCase)
            ? (int)Math.Round(8.0 * scaling)
            : 0;
        int targetY = screen.WorkingArea.Y + floatingOffsetPx;

        Position = new PixelPoint(targetX, targetY);
    }
}
