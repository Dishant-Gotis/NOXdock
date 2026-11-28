using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using NOXdock.App.ViewModels;
using NOXdock.App.Views;
using NOXdock.Infrastructure.DependencyInjection;
using NOXdock.Platform.Windows.DependencyInjection;

namespace NOXdock.App;

/// <summary>
/// Avalonia application entry and DI composition root.
/// </summary>
public sealed partial class App : Application
{
    private IHost? _host;

    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var host = BuildHost();
            host.Start();
            _host = host;

            desktop.MainWindow = host.Services.GetRequiredService<MainWindow>();
            desktop.Exit += (_, _) => DisposeHost();
        }

        base.OnFrameworkInitializationCompleted();
    }

    public static void ConfigureServices(IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.AddNOXdockInfrastructure();
        services.AddNOXdockWindowsPlatform();
        services.AddSingleton<SettingsViewModel>();
        services.AddSingleton<MainWindowViewModel>();
        services.AddSingleton<MainWindow>();
        services.AddTransient<SettingsWindow>();
    }

    private static IHost BuildHost()
    {
        var builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings
        {
            ContentRootPath = AppContext.BaseDirectory
        });

        ConfigureServices(builder.Services);
        return builder.Build();
    }

    private void DisposeHost()
    {
        if (_host is null)
        {
            return;
        }

        _host.StopAsync(TimeSpan.FromSeconds(5)).GetAwaiter().GetResult();
        _host.Dispose();
        _host = null;
    }
}
