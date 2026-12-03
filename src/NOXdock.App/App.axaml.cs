using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using NOXdock.App.ViewModels;
using NOXdock.App.Views;
using NOXdock.Infrastructure.DependencyInjection;
using NOXdock.Infrastructure.Updates;
using NOXdock.Platform.Windows.DependencyInjection;

namespace NOXdock.App;

/// <summary>
/// Avalonia application entry and DI composition root.
/// </summary>
public sealed partial class App : Application
{
    private IHost? _host;
    private MainWindowViewModel? _mainViewModel;
    private ILogger<App>? _logger;

    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var host = BuildHost();
            host.Start();
            _host = host;
            _logger = host.Services.GetService<ILogger<App>>();
            if (_logger is not null)
            {
                LogAppStarting(_logger);
            }

            var settingsVm = host.Services.GetRequiredService<SettingsViewModel>();
            settingsVm.LoadFromDisk();

            _mainViewModel = host.Services.GetRequiredService<MainWindowViewModel>();
            _mainViewModel.LoadStateFromDisk();

            var mainWindow = host.Services.GetRequiredService<MainWindow>();
            desktop.MainWindow = mainWindow;
            desktop.Exit += (_, _) => DisposeHost();

            if (Program.InstanceCoordinator is { } coordinator)
            {
                coordinator.ActivationRequested += OnSecondInstanceActivated;
            }

            if (desktop.Args?.Contains("--settings", StringComparer.OrdinalIgnoreCase) == true)
            {
                _mainViewModel.OpenSettingsCommand.Execute("Home");
            }

            _ = RunStartupUpdateCheckAsync(settingsVm);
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

    private void OnSecondInstanceActivated(string command)
    {
        Dispatcher.UIThread.Post(() =>
        {
            if (string.Equals(command, "settings", StringComparison.OrdinalIgnoreCase))
            {
                _mainViewModel?.OpenSettingsCommand.Execute("Home");
            }
            else
            {
                _mainViewModel?.ToggleExpandedCommand.Execute(null);
            }
        });
    }

    private void OnTrayIconClicked(object? sender, EventArgs e)
        => _mainViewModel?.OpenSettingsCommand.Execute("Home");

    private void OnTrayOpenSettingsClicked(object? sender, EventArgs e)
        => _mainViewModel?.OpenSettingsCommand.Execute("Home");

    private void OnTrayToggleNotchClicked(object? sender, EventArgs e)
        => _mainViewModel?.ToggleExpandedCommand.Execute(null);

    private void OnTrayCheckUpdatesClicked(object? sender, EventArgs e)
        => _mainViewModel?.CheckUpdatesCommand.Execute(null);

    private void OnTrayQuitClicked(object? sender, EventArgs e)
        => _mainViewModel?.QuitAppCommand.Execute(null);

    private async Task RunStartupUpdateCheckAsync(SettingsViewModel settingsVm)
    {
        try
        {
            await Task.Delay(TimeSpan.FromSeconds(4)).ConfigureAwait(false);
            GitHubReleaseUpdateService.CleanupDownloadedUpdates();
            bool found = await settingsVm.CheckForUpdatesSilentlyAsync().ConfigureAwait(false);
            if (found && _mainViewModel is not null)
            {
                Dispatcher.UIThread.Post(() =>
                    _mainViewModel.QuickStatusBanner = $"Update {settingsVm.LatestAvailableVersion} ready");
            }
        }
        catch (Exception)
        {
        }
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
        if (_logger is not null)
        {
            LogAppStopping(_logger);
        }

        _mainViewModel?.SaveStateToDisk();

        if (Program.InstanceCoordinator is { } coordinator)
        {
            coordinator.ActivationRequested -= OnSecondInstanceActivated;
        }

        if (_host is null)
        {
            return;
        }

        _host.StopAsync(TimeSpan.FromSeconds(5)).GetAwaiter().GetResult();
        _host.Dispose();
        _host = null;
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "NOXdock starting up.")]
    private static partial void LogAppStarting(ILogger logger);

    [LoggerMessage(Level = LogLevel.Information, Message = "NOXdock shutting down.")]
    private static partial void LogAppStopping(ILogger logger);
}
