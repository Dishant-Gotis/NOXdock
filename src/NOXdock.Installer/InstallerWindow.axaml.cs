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
/// Modern dark-themed Windows setup and uninstall wizard for NOXdock.
/// </summary>
public sealed partial class InstallerWindow : Window
{
    private const string AppName = "NOXdock";
    private const string AppVersion = "0.1.4";
    private readonly bool _isUninstallMode;
    private readonly bool _isUpdateMode;
    private bool _isComplete;
    private volatile bool _hasFailed;

    public InstallerWindow()
        : this(false, false)
    {
    }

    public InstallerWindow(bool isUninstallMode, bool isUpdateMode = false)
    {
        _isUninstallMode = isUninstallMode;
        _isUpdateMode = isUpdateMode;
        InitializeComponent();

        string defaultInstallDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Programs",
            AppName);

        InstallPathBox.Text = ResolveInstalledLocation() ?? defaultInstallDir;

        if (_isUninstallMode)
        {
            Title = "Uninstall NOXdock";
            HeaderBadgeText.Text = "Uninstall";
            OptionsPanel.IsVisible = false;
            UninstallOptionsPanel.IsVisible = true;
            PrimaryButton.Classes.Remove("primary-btn");
            PrimaryButton.Classes.Add("danger-btn");
            PrimaryButton.Content = "Uninstall NOXdock";
            FooterHint.Text = $"Installed at {InstallPathBox.Text}";
        }
        else if (_isUpdateMode)
        {
            Title = "Updating NOXdock";
            HeaderBadgeText.Text = $"v{AppVersion} Update";
            Opened += async (_, _) => await RunSilentUpdateAsync();
        }
    }

    private async Task RunSilentUpdateAsync()
    {
        string installDir = (InstallPathBox.Text ?? string.Empty).Trim();
        OptionsPanel.IsVisible = false;
        ProgressPanel.IsVisible = true;
        ProgressHeading.Text = $"Updating NOXdock to v{AppVersion}...";
        PrimaryButton.IsEnabled = false;
        CancelButton.IsEnabled = false;

        try
        {
            bool hasStartup = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run")?.GetValue(AppName) is not null;
            await Task.Run(() => PerformInstall(installDir, createDesktop: false, createStartMenu: true, enableStartup: hasStartup));

            string exePath = Path.Combine(installDir, "NOXdock.App.exe");
            if (File.Exists(exePath))
            {
                Process.Start(new ProcessStartInfo(exePath) { UseShellExecute = true });
            }

            ScheduleDownloadedUpdaterCleanup();
            Close();
        }
        catch (Exception ex)
        {
            _hasFailed = true;
            ProgressHeading.Text = "Update failed";
            ProgressDetail.Text = ex.Message;
            CancelButton.Content = "Close";
            CancelButton.IsEnabled = true;
        }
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
            if (!_isUninstallMode && LaunchAfterInstallCheck.IsChecked == true)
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

        if (_isUninstallMode)
        {
            await RunUninstallFlowAsync();
            return;
        }

        await RunInstallFlowAsync();
    }

    private async Task RunInstallFlowAsync()
    {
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
            _hasFailed = true;
            ProgressHeading.Text = "Installation failed";
            ProgressDetail.Text = ex.Message;
            CancelButton.Content = "Close";
            CancelButton.IsEnabled = true;
        }
    }

    private async Task RunUninstallFlowAsync()
    {
        string installDir = (InstallPathBox.Text ?? string.Empty).Trim();
        bool deleteAllData = DeleteAllRadio.IsChecked == true;

        UninstallOptionsPanel.IsVisible = false;
        ProgressPanel.IsVisible = true;
        ProgressHeading.Text = "Uninstalling NOXdock...";
        ProgressDetail.Text = "Stopping running instances...";
        PrimaryButton.IsEnabled = false;
        CancelButton.IsEnabled = false;

        try
        {
            await Task.Run(() => PerformUninstall(installDir, deleteAllData));

            ProgressPanel.IsVisible = false;
            CompleteTitle.Text = "NOXdock has been uninstalled";
            CompleteDetail.Text = deleteAllData
                ? "All NOXdock files, shortcuts, startup entries, and saved user data have been completely removed."
                : "NOXdock application files, shortcuts, and startup entries were removed. Your saved settings were preserved.";
            LaunchAfterInstallCheck.IsVisible = false;
            CompletePanel.IsVisible = true;

            PrimaryButton.Classes.Remove("danger-btn");
            PrimaryButton.Classes.Add("primary-btn");
            PrimaryButton.Content = "Finish";
            PrimaryButton.IsEnabled = true;
            _isComplete = true;
            FooterHint.Text = "Uninstall complete";
        }
        catch (Exception ex)
        {
            _hasFailed = true;
            ProgressHeading.Text = "Uninstall failed";
            ProgressDetail.Text = ex.Message;
            CancelButton.Content = "Close";
            CancelButton.IsEnabled = true;
        }
    }

    private void PerformInstall(string installDir, bool createDesktop, bool createStartMenu, bool enableStartup)
    {
        _hasFailed = false;
        ReportProgress(10, "Stopping any running NOXdock instances...");
        KillRunningAppInstances();

        Directory.CreateDirectory(installDir);
        CleanupStaleOldFiles(installDir);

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

                    ReportProgress(25 + (int)(done / (double)total * 50), $"Extracting {entry.Name}...");
                    ExtractFileWithRetry(entry, targetPath);
                }

                done++;
            }
        }

        string appExePath = Path.Combine(installDir, "NOXdock.App.exe");
        string uninstallerExePath = Path.Combine(installDir, "NOXdock-uninstall.exe");
        string? selfExe = Environment.ProcessPath;
        if (!string.IsNullOrWhiteSpace(selfExe) && File.Exists(selfExe))
        {
            CopyFileWithRenameFallback(selfExe, uninstallerExePath);
        }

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
            DeleteFileIfExists(Path.Combine(startMenuDir, "Uninstall NOXdock.lnk"));
        }

        ReportProgress(95, "Registering Windows startup & uninstall entry...");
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
            uninstallKey.SetValue("UninstallString", $"\"{uninstallerExePath}\" --uninstall");
            uninstallKey.SetValue("NoModify", 1, RegistryValueKind.DWord);
            uninstallKey.SetValue("NoRepair", 1, RegistryValueKind.DWord);
        }

        ReportProgress(100, "Installation complete.");
    }

    private void PerformUninstall(string installDir, bool deleteAllData)
    {
        ReportProgress(15, "Stopping NOXdock...");
        KillRunningAppInstances();

        ReportProgress(35, "Removing Desktop & Start Menu shortcuts...");
        string desktopDir = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
        DeleteFileIfExists(Path.Combine(desktopDir, "NOXdock.lnk"));
        DeleteFileIfExists(Path.Combine(desktopDir, "NOXdock Settings.lnk"));

        string startMenuDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.StartMenu),
            "Programs",
            AppName);
        if (Directory.Exists(startMenuDir))
        {
            Directory.Delete(startMenuDir, recursive: true);
        }

        ReportProgress(55, "Removing Windows registry entries...");
        using (var runKey = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run", writable: true))
        {
            runKey?.DeleteValue(AppName, throwOnMissingValue: false);
        }

        Registry.CurrentUser.DeleteSubKeyTree($@"Software\Microsoft\Windows\CurrentVersion\Uninstall\{AppName}", throwOnMissingSubKey: false);

        if (deleteAllData)
        {
            ReportProgress(75, "Deleting saved settings and local user data...");
            string userDataDir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                AppName);
            if (Directory.Exists(userDataDir))
            {
                Directory.Delete(userDataDir, recursive: true);
            }
        }

        ReportProgress(90, "Removing application files...");
        if (!string.IsNullOrWhiteSpace(installDir) && Directory.Exists(installDir))
        {
            foreach (string file in Directory.EnumerateFiles(installDir))
            {
                if (string.Equals(Path.GetFileName(file), "NOXdock-uninstall.exe", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                DeleteFileIfExists(file);
            }

            // Schedule cleanup of NOXdock-uninstall.exe and empty install folder after this process exits.
            ScheduleSelfCleanup(installDir);
        }

        ReportProgress(100, "Uninstall complete.");
    }

    private static string? ResolveInstalledLocation()
    {
        using var key = Registry.CurrentUser.OpenSubKey($@"Software\Microsoft\Windows\CurrentVersion\Uninstall\{AppName}");
        string? location = key?.GetValue("InstallLocation") as string;
        if (!string.IsNullOrWhiteSpace(location))
        {
            return location;
        }

        string? selfDir = Path.GetDirectoryName(Environment.ProcessPath);
        return !string.IsNullOrWhiteSpace(selfDir) && File.Exists(Path.Combine(selfDir, "NOXdock.App.exe"))
            ? selfDir
            : null;
    }

    private static void ExtractFileWithRetry(ZipArchiveEntry entry, string targetPath)
    {
        for (int attempt = 0; attempt < 6; attempt++)
        {
            try
            {
                entry.ExtractToFile(targetPath, overwrite: true);
                return;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                if (attempt == 5)
                {
                    // Windows allows renaming a mapped .exe/.dll while in use so the new file can be placed immediately.
                    if (File.Exists(targetPath))
                    {
                        string oldPath = $"{targetPath}.{Guid.NewGuid():N}.old";
                        File.Move(targetPath, oldPath, overwrite: true);
                        entry.ExtractToFile(targetPath, overwrite: true);
                        return;
                    }

                    throw;
                }

                Thread.Sleep(250);
            }
        }
    }

    private static void CopyFileWithRenameFallback(string sourcePath, string targetPath)
    {
        try
        {
            File.Copy(sourcePath, targetPath, overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            if (File.Exists(targetPath))
            {
                string oldPath = $"{targetPath}.{Guid.NewGuid():N}.old";
                File.Move(targetPath, oldPath, overwrite: true);
                File.Copy(sourcePath, targetPath, overwrite: true);
                return;
            }

            throw;
        }
    }

    private static void CleanupStaleOldFiles(string installDir)
    {
        try
        {
            foreach (string oldFile in Directory.EnumerateFiles(installDir, "*.old"))
            {
                DeleteFileIfExists(oldFile);
            }
        }
        catch (Exception)
        {
        }
    }

    private static void KillRunningAppInstances()
    {
        bool killedAny = false;
        foreach (var proc in Process.GetProcessesByName("NOXdock.App"))
        {
            try
            {
                proc.Kill(entireProcessTree: true);
                proc.WaitForExit(3000);
                killedAny = true;
            }
            catch (Exception)
            {
            }
            finally
            {
                proc.Dispose();
            }
        }

        if (killedAny)
        {
            Thread.Sleep(300);
        }
    }

    private static void DeleteFileIfExists(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch (Exception)
        {
        }
    }

    private static void ScheduleDownloadedUpdaterCleanup()
    {
        try
        {
            string? selfExe = Environment.ProcessPath;
            if (string.IsNullOrWhiteSpace(selfExe) || !File.Exists(selfExe))
            {
                return;
            }

            string updatesRoot = Path.GetFullPath(Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                AppName,
                "updates"));
            string fullSelfPath = Path.GetFullPath(selfExe);
            if (!fullSelfPath.StartsWith(updatesRoot + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            string cmdArgs = $"/c timeout /t 2 /nobreak > nul & del /f /q \"{fullSelfPath}\"";
            Process.Start(new ProcessStartInfo("cmd.exe", cmdArgs)
            {
                CreateNoWindow = true,
                UseShellExecute = false,
                WindowStyle = ProcessWindowStyle.Hidden
            });
        }
        catch (Exception)
        {
        }
    }

    private static void ScheduleSelfCleanup(string installDir)
    {
        try
        {
            string cmdArgs = $"/c timeout /t 2 /nobreak > nul & rmdir /s /q \"{installDir}\"";
            Process.Start(new ProcessStartInfo("cmd.exe", cmdArgs)
            {
                CreateNoWindow = true,
                UseShellExecute = false,
                WindowStyle = ProcessWindowStyle.Hidden
            });
        }
        catch (Exception)
        {
        }
    }

    private void ReportProgress(int percent, string message)
    {
        if (_hasFailed)
        {
            return;
        }

        Dispatcher.UIThread.Post(() =>
        {
            if (_hasFailed)
            {
                return;
            }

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
