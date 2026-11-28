using Avalonia;
using Avalonia.Headless;

[assembly: AvaloniaTestApplication(typeof(NOXdock.App.Tests.TestAppBuilder))]

namespace NOXdock.App.Tests;

public sealed class TestAppBuilder
{
    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<App>()
            .UseHeadless(new AvaloniaHeadlessPlatformOptions());
}
