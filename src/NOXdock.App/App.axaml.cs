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
    private MainWindowViewModel? _mainViewModel;

    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var host = BuildHost();
            host.Start();
            _host = host;

            var settingsVm = host.Services.GetRequiredService<SettingsViewModel>();
            settingsVm.LoadFromDisk();

            _mainViewModel = host.Services.GetRequiredService<MainWindowViewModel>();
            var mainWindow = host.Services.GetRequiredService<MainWindow>();
            desktop.MainWindow = mainWindow;
            desktop.Exit += (_, _) => DisposeHost();

            if (desktop.Args?.Contains("--settings", StringComparer.OrdinalIgnoreCase) == true)
            {
                _mainViewModel.OpenSettingsCommand.Execute("Home");
            }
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

    private void OnTrayIconClicked(object? sender, EventArgs e)
        => _mainViewModel?.OpenSettingsCommand.Execute("Home");

    private void OnTrayOpenSettingsClicked(object? sender, EventArgs e)
        => _mainViewModel?.OpenSettingsCommand.Execute("Home");

    private void OnTrayToggleNotchClicked(object? sender, EventArgs e)
        => _mainViewModel?.ToggleExpandedCommand.Execute(null);

    private void OnTrayQuitClicked(object? sender, EventArgs e)
        => _mainViewModel?.QuitAppCommand.Execute(null);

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
