using Avalonia;
using NOXdock.Infrastructure.Developers;
using NOXdock.Infrastructure.Lifecycle;

namespace NOXdock.App;

internal static class Program
{
    internal static SingleInstanceCoordinator? InstanceCoordinator { get; private set; }

    [STAThread]
    public static int Main(string[] args)
    {
        if (args.Contains("--hook", StringComparer.OrdinalIgnoreCase))
        {
            return NamedPipeDeveloperBridge.RunHookModeAsync().GetAwaiter().GetResult();
        }

        if (args.Contains("--mcp", StringComparer.OrdinalIgnoreCase))
        {
            return NamedPipeDeveloperBridge.RunMcpStdioModeAsync().GetAwaiter().GetResult();
        }

        using var coordinator = new SingleInstanceCoordinator();
        if (!coordinator.TryAcquireOrNotifyExisting(args))
        {
            return 0;
        }

        InstanceCoordinator = coordinator;
        int exitCode = BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
        InstanceCoordinator = null;
        return exitCode;
    }

    // Must remain public static for the Avalonia designer and headless harness.
    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .WithInterFont()
            .LogToTrace();
}
