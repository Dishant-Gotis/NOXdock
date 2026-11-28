using Microsoft.Extensions.DependencyInjection;
using NOXdock.Core.Abstractions;
using NOXdock.Platform.Windows.DependencyInjection;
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
}
