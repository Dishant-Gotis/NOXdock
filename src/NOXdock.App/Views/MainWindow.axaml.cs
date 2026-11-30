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
    private readonly DispatcherTimer _collapseDebounceTimer;
    private readonly DispatcherTimer _shrinkWindowTimer;
    private readonly DispatcherTimer _hoverPollTimer;
    private int _hoverDwellMs;
    private SettingsWindow? _settingsWindow;

    public MainWindowViewModel ViewModel => (MainWindowViewModel)DataContext!;

    public MainWindow()
        : this(new MainWindowViewModel(), null)
    {
    }

    public MainWindow(MainWindowViewModel viewModel, IWindowClickThroughService? clickThroughService = null)
    {
        InitializeComponent();
        DataContext = viewModel;
        _clickThroughService = clickThroughService;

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
            ApplyWindowBounds(isExpanded: ViewModel.IsExpanded);
            SyncClickThroughState();
        };
        Deactivated += OnWindowDeactivated;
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
        if (ViewModel.IsExpanded || !ViewModel.Settings.OpenOnHover || _clickThroughService is null)
        {
            _hoverDwellMs = 0;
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
        int screenTopY = screen.WorkingArea.Y;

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
                _hoverPollTimer.Stop();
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

        if (shouldClickThrough)
        {
            _hoverDwellMs = 0;
            _hoverPollTimer.Start();
        }
        else
        {
            _hoverDwellMs = 0;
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
            _settingsWindow.Activate();
            return;
        }

        _settingsWindow = new SettingsWindow(ViewModel.Settings);
        _settingsWindow.Closed += (_, _) => _settingsWindow = null;
        _settingsWindow.Show();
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
            && e.PropertyName is nameof(MainWindowViewModel.ShowNotchMedia) or nameof(MainWindowViewModel.IsTucked))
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
            targetWidth = ViewModel.ShowNotchMedia ? CollapsedMediaWidthDip : CollapsedWidthDip;
            targetHeight = CollapsedHeightDip;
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
        int targetY = screen.WorkingArea.Y;

        Position = new PixelPoint(targetX, targetY);
    }
}
