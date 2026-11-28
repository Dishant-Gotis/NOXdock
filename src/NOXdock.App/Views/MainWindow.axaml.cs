using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Threading;
using NOXdock.App.ViewModels;

namespace NOXdock.App.Views;

/// <summary>
/// Frameless top-screen Dynamic Island window supporting collapsed notch and hover-expanded states.
/// </summary>
public sealed partial class MainWindow : Window
{
    public const double CollapsedWidthDip = 220.0;
    public const double CollapsedHeightDip = 36.0;
    public const double ExpandedWidthDip = 620.0;
    public const double ExpandedHeightDip = 200.0;

    private readonly DispatcherTimer _collapseDebounceTimer;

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
            Interval = TimeSpan.FromMilliseconds(350)
        };
        _collapseDebounceTimer.Tick += OnCollapseTimerTick;

        viewModel.PropertyChanged += OnViewModelPropertyChanged;

        Loaded += (_, _) => UpdateLayoutForState();
        Deactivated += OnWindowDeactivated;
    }

    protected override void OnPointerEntered(PointerEventArgs e)
    {
        base.OnPointerEntered(e);
        _collapseDebounceTimer.Stop();

        if (ViewModel is { IsExpanded: false } vm)
        {
            vm.Expand();
        }
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);

        if (ViewModel is { IsExpanded: true, IsPinned: false })
        {
            _collapseDebounceTimer.Stop();
            _collapseDebounceTimer.Start();
        }
    }

    private void OnCollapseTimerTick(object? sender, EventArgs e)
    {
        _collapseDebounceTimer.Stop();

        if (ViewModel is { IsExpanded: true, IsPinned: false } vm)
        {
            vm.Collapse();
        }
    }

    private void OnWindowDeactivated(object? sender, EventArgs e)
    {
        if (ViewModel is { IsExpanded: true, IsPinned: false } vm)
        {
            vm.Collapse();
        }
    }

    private void OnNotchPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (ViewModel is { IsExpanded: false } vm)
        {
            vm.Expand();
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
        double targetWidth = isExpanded ? ExpandedWidthDip : CollapsedWidthDip;
        double targetHeight = isExpanded ? ExpandedHeightDip : CollapsedHeightDip;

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
        int widthPx = (int)(targetWidthDip * scaling);
        int targetX = screen.WorkingArea.X + ((screen.WorkingArea.Width - widthPx) / 2);
        int targetY = screen.WorkingArea.Y;

        Position = new PixelPoint(targetX, targetY);
    }
}
