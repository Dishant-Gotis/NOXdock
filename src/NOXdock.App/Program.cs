using Avalonia;
using NOXdock.Infrastructure.Lifecycle;

namespace NOXdock.App;

internal static class Program
{
    internal static SingleInstanceCoordinator? InstanceCoordinator { get; private set; }

    [STAThread]
    public static void Main(string[] args)
    {
        using var coordinator = new SingleInstanceCoordinator();
        if (!coordinator.TryAcquireOrNotifyExisting(args))
        {
            return;
        }

        InstanceCoordinator = coordinator;
        BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
        InstanceCoordinator = null;
    }

    // Must remain public static for the Avalonia designer and headless harness.
    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .WithInterFont()
            .LogToTrace();
}
