using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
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

        Loaded += (_, _) => ApplyWindowBounds(isExpanded: ViewModel.IsExpanded);
        Deactivated += OnWindowDeactivated;
    }

    private void OnIslandPointerEntered(object? sender, PointerEventArgs e)
    {
        _collapseDebounceTimer.Stop();
        _shrinkWindowTimer.Stop();

        if (ViewModel is { IsExpanded: false } vm)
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
            // Keep the expanded transparent OS window alive until the 360ms collapse morph finishes, then shrink to notch size.
            _shrinkWindowTimer.Stop();
            _shrinkWindowTimer.Start();
        }
    }

    private void ApplyWindowBounds(bool isExpanded)
    {
        double targetWidth = isExpanded ? ExpandedWindowWidthDip : CollapsedWidthDip;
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
