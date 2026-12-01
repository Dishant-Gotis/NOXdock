using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using NOXdock.Core.Developers;
using NOXdock.Core.Updates;
using NOXdock.Infrastructure.Developers;
using NOXdock.Infrastructure.Logging;
using NOXdock.Infrastructure.Updates;

namespace NOXdock.Infrastructure.DependencyInjection;

/// <summary>
/// Registers NOXdock infrastructure services into the application dependency container.
/// </summary>
public static class InfrastructureServiceCollectionExtensions
{
    public static IServiceCollection AddNOXdockInfrastructure(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.TryAddSingleton(TimeProvider.System);
        services.TryAddSingleton<IAppUpdateService, GitHubReleaseUpdateService>();
        services.TryAddSingleton<IDeveloperActivityProvider, NamedPipeDeveloperBridge>();
        services.AddLogging(builder => builder.AddProvider(new RedactingFileLoggerProvider()));
        return services;
    }
}
