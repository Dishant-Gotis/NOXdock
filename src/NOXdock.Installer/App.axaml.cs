using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;

namespace NOXdock.Installer;

/// <summary>
/// Installer and uninstaller application entrypoint.
/// </summary>
public sealed partial class App : Application
{
    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            bool isUninstall = desktop.Args?.Contains("--uninstall", StringComparer.OrdinalIgnoreCase) == true
                || string.Equals(Path.GetFileName(Environment.ProcessPath), "NOXdock-uninstall.exe", StringComparison.OrdinalIgnoreCase);
            bool isUpdate = !isUninstall && desktop.Args?.Contains("--update", StringComparer.OrdinalIgnoreCase) == true;

            desktop.MainWindow = new InstallerWindow(isUninstall, isUpdate);
        }

        base.OnFrameworkInitializationCompleted();
    }
}
