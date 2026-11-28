using System.Diagnostics;
using System.Globalization;
using System.IO.Compression;
using System.Reflection;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Microsoft.Win32;

namespace NOXdock.Installer;

/// <summary>
/// Modern dark-themed Windows setup wizard for installing NOXdock.
/// </summary>
public sealed partial class InstallerWindow : Window
{
    private const string AppName = "NOXdock";
    private const string AppVersion = "0.1.0";
    private bool _isComplete;

    public InstallerWindow()
    {
        InitializeComponent();

        string localPrograms = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Programs",
            AppName);

        InstallPathBox.Text = localPrograms;
    }

    private async void OnBrowseClickedAsync(object? sender, RoutedEventArgs e)
    {
        var topLevel = GetTopLevel(this);
        if (topLevel?.StorageProvider is null)
        {
            return;
        }

        var folders = await topLevel.StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
        {
            Title = "Choose NOXdock installation folder",
            AllowMultiple = false
        });

        if (folders.Count > 0)
        {
            string? path = folders[0].TryGetLocalPath();
            if (!string.IsNullOrWhiteSpace(path))
            {
                InstallPathBox.Text = Path.Combine(path, AppName);
            }
        }
    }

    private void OnCancelClicked(object? sender, RoutedEventArgs e) => Close();

    private async void OnPrimaryClickedAsync(object? sender, RoutedEventArgs e)
    {
        if (_isComplete)
        {
            if (LaunchAfterInstallCheck.IsChecked == true)
            {
                string exePath = Path.Combine(InstallPathBox.Text ?? string.Empty, "NOXdock.App.exe");
                if (File.Exists(exePath))
                {
                    Process.Start(new ProcessStartInfo(exePath, "--settings") { UseShellExecute = true });
                }
            }

            Close();
            return;
        }

        string installDir = (InstallPathBox.Text ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(installDir))
        {
            FooterHint.Text = "Please choose a valid installation folder.";
            return;
        }

        bool createDesktop = DesktopShortcutCheck.IsChecked == true;
        bool createStartMenu = StartMenuShortcutCheck.IsChecked == true;
        bool enableStartup = StartupCheck.IsChecked == true;

        OptionsPanel.IsVisible = false;
        ProgressPanel.IsVisible = true;
        PrimaryButton.IsEnabled = false;
        CancelButton.IsEnabled = false;

        try
        {
            await Task.Run(() => PerformInstall(installDir, createDesktop, createStartMenu, enableStartup));

            ProgressPanel.IsVisible = false;
            CompletePanel.IsVisible = true;
            PrimaryButton.Content = "Finish";
            PrimaryButton.IsEnabled = true;
            _isComplete = true;
            FooterHint.Text = $"Installed to {installDir}";
        }
        catch (Exception ex)
        {
            ProgressHeading.Text = "Installation failed";
            ProgressDetail.Text = ex.Message;
            CancelButton.Content = "Close";
            CancelButton.IsEnabled = true;
        }
    }

    private void PerformInstall(string installDir, bool createDesktop, bool createStartMenu, bool enableStartup)
    {
        ReportProgress(10, "Stopping any running NOXdock instances...");
        foreach (var proc in Process.GetProcessesByName("NOXdock.App"))
        {
            try
            {
                proc.Kill(entireProcessTree: true);
                proc.WaitForExit(3000);
            }
            catch (Exception)
            {
            }
        }

        Directory.CreateDirectory(installDir);

        ReportProgress(25, "Extracting NOXdock application payload...");
        using var payloadStream = Assembly.GetExecutingAssembly().GetManifestResourceStream("NOXdockPayload.zip")
            ?? throw new InvalidOperationException("Embedded NOXdockPayload.zip was not found in setup.");

        using (var archive = new ZipArchive(payloadStream, ZipArchiveMode.Read))
        {
            int total = Math.Max(1, archive.Entries.Count);
            int done = 0;

            foreach (var entry in archive.Entries)
            {
                string targetPath = Path.GetFullPath(Path.Combine(installDir, entry.FullName));
                if (!targetPath.StartsWith(Path.GetFullPath(installDir), StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                if (string.IsNullOrEmpty(entry.Name))
                {
                    Directory.CreateDirectory(targetPath);
                }
                else
                {
                    string? parent = Path.GetDirectoryName(targetPath);
                    if (!string.IsNullOrEmpty(parent))
                    {
                        Directory.CreateDirectory(parent);
                    }

                    entry.ExtractToFile(targetPath, overwrite: true);
                }

                done++;
                int pct = 25 + (int)(done / (double)total * 55);
                ReportProgress(pct, $"Extracting {entry.Name}...");
            }
        }

        string appExePath = Path.Combine(installDir, "NOXdock.App.exe");
        string iconPath = Path.Combine(installDir, "noxdock.ico");
        if (!File.Exists(iconPath))
        {
            iconPath = appExePath;
        }

        ReportProgress(85, "Creating shortcuts...");
        if (createDesktop)
        {
            string desktopDir = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
            CreateShortcut(Path.Combine(desktopDir, "NOXdock.lnk"), appExePath, string.Empty, installDir, iconPath, "Launch NOXdock Dynamic Island");
            CreateShortcut(Path.Combine(desktopDir, "NOXdock Settings.lnk"), appExePath, "--settings", installDir, iconPath, "Configure NOXdock Notch & Settings");
        }

        if (createStartMenu)
        {
            string startMenuDir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.StartMenu),
                "Programs",
                AppName);
            Directory.CreateDirectory(startMenuDir);
            CreateShortcut(Path.Combine(startMenuDir, "NOXdock.lnk"), appExePath, string.Empty, installDir, iconPath, "Launch NOXdock Dynamic Island");
            CreateShortcut(Path.Combine(startMenuDir, "NOXdock Settings.lnk"), appExePath, "--settings", installDir, iconPath, "Configure NOXdock Notch & Settings");
        }

        ReportProgress(95, "Registering Windows startup & app entry...");
        using (var runKey = Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run"))
        {
            if (enableStartup)
            {
                runKey.SetValue(AppName, $"\"{appExePath}\"");
            }
            else
            {
                runKey.DeleteValue(AppName, throwOnMissingValue: false);
            }
        }

        using (var uninstallKey = Registry.CurrentUser.CreateSubKey($@"Software\Microsoft\Windows\CurrentVersion\Uninstall\{AppName}"))
        {
            uninstallKey.SetValue("DisplayName", AppName);
            uninstallKey.SetValue("DisplayVersion", AppVersion);
            uninstallKey.SetValue("Publisher", "NOXdock");
            uninstallKey.SetValue("InstallLocation", installDir);
            uninstallKey.SetValue("DisplayIcon", iconPath);
            uninstallKey.SetValue("NoModify", 1, RegistryValueKind.DWord);
            uninstallKey.SetValue("NoRepair", 1, RegistryValueKind.DWord);
        }

        ReportProgress(100, "Installation complete.");
    }

    private void ReportProgress(int percent, string message)
    {
        Dispatcher.UIThread.Post(() =>
        {
            InstallProgressBar.Value = percent;
            ProgressDetail.Text = message;
        });
    }

    private static void CreateShortcut(
        string shortcutPath,
        string targetPath,
        string arguments,
        string workingDirectory,
        string iconPath,
        string description)
    {
        var shellType = Type.GetTypeFromProgID("WScript.Shell");
        if (shellType is null)
        {
            return;
        }

        object? shell = Activator.CreateInstance(shellType);
        if (shell is null)
        {
            return;
        }

        object? shortcut = shellType.InvokeMember(
            "CreateShortcut",
            BindingFlags.InvokeMethod,
            null,
            shell,
            [shortcutPath],
            CultureInfo.InvariantCulture);

        if (shortcut is null)
        {
            return;
        }

        var scType = shortcut.GetType();
        scType.InvokeMember("TargetPath", BindingFlags.SetProperty, null, shortcut, [targetPath], CultureInfo.InvariantCulture);
        scType.InvokeMember("Arguments", BindingFlags.SetProperty, null, shortcut, [arguments], CultureInfo.InvariantCulture);
        scType.InvokeMember("WorkingDirectory", BindingFlags.SetProperty, null, shortcut, [workingDirectory], CultureInfo.InvariantCulture);
        scType.InvokeMember("IconLocation", BindingFlags.SetProperty, null, shortcut, [iconPath], CultureInfo.InvariantCulture);
        scType.InvokeMember("Description", BindingFlags.SetProperty, null, shortcut, [description], CultureInfo.InvariantCulture);
        scType.InvokeMember("Save", BindingFlags.InvokeMethod, null, shortcut, null, CultureInfo.InvariantCulture);
    }
}
