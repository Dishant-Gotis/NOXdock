using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Input;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using NOXdock.App.ViewModels;

namespace NOXdock.App.Views;

/// <summary>
/// Frameless top-screen Dynamic Island window supporting a unified morph transition
/// between the compact notch and the expanded dashboard.
/// </summary>
public sealed partial class MainWindow : Window
{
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

    private readonly DispatcherTimer _collapseDebounceTimer;
    private readonly DispatcherTimer _shrinkWindowTimer;
    private SettingsWindow? _settingsWindow;

    public MainWindowViewModel ViewModel => (MainWindowViewModel)DataContext!;

    public MainWindow()
        : this(new MainWindowViewModel())
    {
    }

    public MainWindow(MainWindowViewModel viewModel)
    {
        InitializeComponent();
        DataContext = viewModel;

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

        viewModel.PropertyChanged += OnViewModelPropertyChanged;
        viewModel.OpenSettingsRequested += OnOpenSettingsRequested;
        viewModel.QuitRequested += OnQuitRequested;
        viewModel.OpenTrayFilePickerRequested += OnOpenTrayFilePickerRequestedAsync;
        viewModel.CopyTextToClipboardRequested += OnCopyTextToClipboardRequestedAsync;
        viewModel.CaptureClipboardRequested += OnCaptureClipboardRequestedAsync;

        TrayDropZone.AddHandler(DragDrop.DropEvent, OnTrayFilesDropped);

        Loaded += (_, _) => ApplyWindowBounds(isExpanded: ViewModel.IsExpanded);
        Deactivated += OnWindowDeactivated;
    }

    private void OnIslandPointerEntered(object? sender, PointerEventArgs e)
    {
        _collapseDebounceTimer.Stop();
        _shrinkWindowTimer.Stop();

        if (ViewModel is { IsExpanded: false } vm && vm.Settings.OpenOnHover)
        {
            vm.Expand();
        }
    }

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
        else if (e.PropertyName == nameof(MainWindowViewModel.ShowNotchMedia) && !ViewModel.IsExpanded)
        {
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
            ApplyWindowBounds(isExpanded: true);
        }
        else
        {
            // Keep the expanded transparent OS window alive until the 520ms collapse morph finishes, then shrink to notch size.
            _shrinkWindowTimer.Stop();
            _shrinkWindowTimer.Start();
        }
    }

    private void ApplyWindowBounds(bool isExpanded)
    {
        double collapsedWidth = ViewModel.ShowNotchMedia ? CollapsedMediaWidthDip : CollapsedWidthDip;
        double targetWidth = isExpanded ? ExpandedWindowWidthDip : collapsedWidth;
        double targetHeight = isExpanded ? ExpandedWindowHeightDip : CollapsedHeightDip;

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
