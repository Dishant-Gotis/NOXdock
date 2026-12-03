using Microsoft.Extensions.DependencyInjection;
using NOXdock.Core.Abstractions;
using NOXdock.Platform.Windows.DependencyInjection;
using NOXdock.Platform.Windows.Windowing;
using Xunit;

namespace NOXdock.Platform.Windows.Tests;

public sealed class WindowsPlatformDiTests
{
    [Fact]
    public void AddNOXdockWindowsPlatform_ResolvesEnvironmentProbe()
    {
        var services = new ServiceCollection();

        services.AddNOXdockWindowsPlatform();

        using var provider = services.BuildServiceProvider();
        var probe = provider.GetRequiredService<IPlatformEnvironment>();

        Assert.True(probe.IsWindowsHost);
        Assert.True(probe.OsVersion.Major >= 10);
        Assert.False(string.IsNullOrWhiteSpace(probe.ProcessArchitecture));
    }

    [Fact]
    public void ComputeToolWindowExStyle_SetsToolWindowAndClearsAppWindow()
    {
        const nint wsExTransparent = 0x00000020;
        const nint wsExToolWindow = 0x00000080;
        const nint wsExAppWindow = 0x00040000;

        nint result = WindowsClickThroughService.ComputeToolWindowExStyle(wsExTransparent | wsExAppWindow);

        Assert.NotEqual(0, result & wsExToolWindow);
        Assert.NotEqual(0, result & wsExTransparent);
        Assert.Equal(0, result & wsExAppWindow);
    }
}
