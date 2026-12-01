using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using NOXdock.Core.Abstractions;
using NOXdock.Core.Calls;
using NOXdock.Core.Media;
using NOXdock.Core.Notifications;
using NOXdock.Core.Shell;
using NOXdock.Platform.Windows.Calls;
using NOXdock.Platform.Windows.Diagnostics;
using NOXdock.Platform.Windows.Input;
using NOXdock.Platform.Windows.Media;
using NOXdock.Platform.Windows.Notifications;
using NOXdock.Platform.Windows.Windowing;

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
        services.TryAddSingleton<IMediaSessionProvider, WindowsMediaSessionProvider>();
        services.TryAddSingleton<IAudioMeterProvider, WindowsAudioMeterProvider>();
        services.TryAddSingleton<IWindowClickThroughService, WindowsClickThroughService>();
        services.TryAddSingleton<IGlobalHotkeyService, WindowsGlobalHotkeyService>();
        services.TryAddSingleton<IFullscreenDetector, WindowsFullscreenDetector>();
        services.TryAddSingleton<INotificationFeedProvider, WindowsNotificationFeedProvider>();
        services.TryAddSingleton<ICallControlProvider, WindowsCallControlProvider>();
        return services;
    }
}
