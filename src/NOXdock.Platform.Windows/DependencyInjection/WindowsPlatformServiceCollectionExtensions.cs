using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using NOXdock.Core.Abstractions;
using NOXdock.Platform.Windows.Diagnostics;

namespace NOXdock.Platform.Windows.DependencyInjection;

/// <summary>
/// Registers Windows-specific platform adapters behind NOXdock.Core abstractions.
/// </summary>
public static class WindowsPlatformServiceCollectionExtensions
{
    public static IServiceCollection AddNOXdockWindowsPlatform(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.TryAddSingleton<IPlatformEnvironment, WindowsEnvironmentProbe>();
        return services;
    }
}
