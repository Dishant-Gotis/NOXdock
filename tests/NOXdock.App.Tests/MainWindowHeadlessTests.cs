using Avalonia.Headless.XUnit;
using Microsoft.Extensions.DependencyInjection;
using NOXdock.App.ViewModels;
using NOXdock.App.Views;
using NOXdock.Core.Shell;
using Xunit;

namespace NOXdock.App.Tests;

public sealed class MainWindowHeadlessTests
{
    [AvaloniaFact]
    public void MainWindow_StartsCollapsedAndExpandsToDynamicIslandDimensions()
    {
        var services = new ServiceCollection();
        App.ConfigureServices(services);

        using var provider = services.BuildServiceProvider();
        var viewModel = provider.GetRequiredService<MainWindowViewModel>();
        var window = provider.GetRequiredService<MainWindow>();

        window.Show();

        // Initial Collapsed Notch state
        Assert.Equal(IslandShellState.Collapsed, viewModel.ShellState);
        Assert.False(viewModel.IsExpanded);
        Assert.Equal(MainWindow.CollapsedWidthDip, window.Width);
        Assert.Equal(MainWindow.CollapsedHeightDip, window.Height);

        // Toggle / Expand to Dynamic Island Home
        viewModel.ToggleExpandedCommand.Execute(null);

        Assert.Equal(IslandShellState.ExpandedHome, viewModel.ShellState);
        Assert.True(viewModel.IsExpanded);
        Assert.Equal(MainWindow.ExpandedWindowWidthDip, window.Width);
        Assert.Equal(MainWindow.ExpandedWindowHeightDip, window.Height);

        // Collapse back to Notch (transitions run asynchronously before window bounds shrink)
        viewModel.CollapseCommand.Execute(null);

        Assert.Equal(IslandShellState.Collapsed, viewModel.ShellState);
        Assert.False(viewModel.IsExpanded);
    }

    [AvaloniaFact]
    public void MainWindowViewModel_ClockAndModuleNavigation_WorkAccurately()
    {
        var viewModel = new MainWindowViewModel();

        Assert.NotEmpty(viewModel.FormattedTime);
        Assert.NotEmpty(viewModel.FormattedDate);
        Assert.Equal("home", viewModel.ActiveModuleId);

        viewModel.SelectModuleCommand.Execute("agenda");

        Assert.Equal("agenda", viewModel.ActiveModuleId);
        Assert.Equal(IslandShellState.ExpandedModule, viewModel.ShellState);
        Assert.True(viewModel.IsExpanded);

        viewModel.TogglePinCommand.Execute(null);
        Assert.True(viewModel.IsPinned);
    }
}
