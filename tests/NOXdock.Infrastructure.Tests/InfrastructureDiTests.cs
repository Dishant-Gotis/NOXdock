using Microsoft.Extensions.DependencyInjection;
using NOXdock.Infrastructure.DependencyInjection;
using Xunit;

namespace NOXdock.Infrastructure.Tests;

public sealed class InfrastructureDiTests
{
    [Fact]
    public void AddNOXdockInfrastructure_RegistersSystemTimeProvider()
    {
        var services = new ServiceCollection();

        services.AddNOXdockInfrastructure();

        using var provider = services.BuildServiceProvider();
        Assert.Same(TimeProvider.System, provider.GetRequiredService<TimeProvider>());
    }
}
