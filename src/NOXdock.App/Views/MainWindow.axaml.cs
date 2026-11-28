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
    private const int HoverDwellThresholdMs = 350;
    private const int OverlapPollIntervalMs = 250;

    private readonly IWindowClickThroughService? _clickThroughService;
    private readonly DispatcherTimer _collapseDebounceTimer;
    private readonly DispatcherTimer _shrinkWindowTimer;
    private readonly DispatcherTimer _hoverPollTimer;
    private readonly DispatcherTimer _overlapPollTimer;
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
            Interval = TimeSpan.FromMilliseconds(560)
        };
        _shrinkWindowTimer.Tick += OnShrinkWindowTick;

        _hoverPollTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromMilliseconds(HoverPollIntervalMs)
        };
        _hoverPollTimer.Tick += OnHoverPollTick;

        _overlapPollTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromMilliseconds(OverlapPollIntervalMs)
        };
        _overlapPollTimer.Tick += OnOverlapPollTick;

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
            UpdateOverlapState();
            ApplyWindowBounds(isExpanded: ViewModel.IsExpanded);
            SyncClickThroughState();
            if (_clickThroughService is not null && GetNativeHandle() != 0)
            {
                _overlapPollTimer.Start();
            }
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

    private void OnOverlapPollTick(object? sender, EventArgs e) => UpdateOverlapState();

    private void UpdateOverlapState()
    {
        if (_clickThroughService is null || ViewModel.IsExpanded)
        {
            return;
        }

        nint hwnd = GetNativeHandle();
        var screen = Screens.ScreenFromWindow(this) ?? Screens.Primary;
        if (hwnd == 0 || screen is null)
        {
            return;
        }

        double scaling = RenderScaling > 0 ? RenderScaling : 1.0;
        int notchWidthPx = (int)Math.Round(CollapsedWidthDip * scaling);
        int notchHeightPx = (int)Math.Round(CollapsedHeightDip * scaling);
        int leftPx = screen.WorkingArea.X + ((screen.WorkingArea.Width - notchWidthPx) / 2);
        int topPx = screen.WorkingArea.Y;

        ViewModel.IsOverlapped = _clickThroughService.IsTopRegionOverlapped(
            hwnd,
            leftPx,
            topPx,
            leftPx + notchWidthPx,
            topPx + notchHeightPx);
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
        if (hwnd == 0 || !_clickThroughService.TryGetCursorScreenPosition(out int cx, out int cy))
        {
            return;
        }

        double scaling = RenderScaling > 0 ? RenderScaling : 1.0;
        double activeVisualWidthDip = ViewModel.IsTucked
            ? TuckedWidthDip
            : (ViewModel.ShowNotchMedia ? CollapsedMediaWidthDip : CollapsedWidthDip);
        double activeVisualHeightDip = ViewModel.IsTucked ? TuckedHeightDip : CollapsedHeightDip;

        int visualWidthPx = (int)Math.Round(activeVisualWidthDip * scaling);
        int visualHeightPx = (int)Math.Round(activeVisualHeightDip * scaling);
        int windowWidthPx = (int)Math.Round(Width * scaling);
        int visualLeftPx = Position.X + ((windowWidthPx - visualWidthPx) / 2);

        bool insideZone = cx >= visualLeftPx
            && cx <= visualLeftPx + visualWidthPx
            && cy >= Position.Y
            && cy <= Position.Y + visualHeightPx;

        if (!insideZone || _clickThroughService.IsPrimaryMouseButtonDown() || _clickThroughService.IsAltKeyDown())
        {
            _hoverDwellMs = 0;
            if (ViewModel.IsHoveringNotch)
            {
                ViewModel.IsHoveringNotch = false;
            }

            return;
        }

        // Stage 1: Tucked strip -> morph immediately into Small Notch on hover
        if (ViewModel.IsTucked)
        {
            _hoverDwellMs = 0;
            ViewModel.IsHoveringNotch = true;
            return;
        }

        // Stage 2: Small Notch -> keep hovering for 350ms to morph into Complete Dashboard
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
        else if (!ViewModel.IsExpanded && e.PropertyName is nameof(MainWindowViewModel.ShowNotchMedia) or nameof(MainWindowViewModel.IsTucked))
        {
            if (ViewModel.IsTucked)
            {
                _shrinkWindowTimer.Stop();
                _shrinkWindowTimer.Start();
            }
            else
            {
                _shrinkWindowTimer.Stop();
                ApplyWindowBounds(isExpanded: false);
            }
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
