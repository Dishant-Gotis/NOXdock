using System.Runtime.InteropServices;
using NOXdock.Core.Abstractions;

namespace NOXdock.Platform.Windows.Diagnostics;

/// <summary>
/// Reports sanitized Windows runtime and architecture facts for local diagnostics.
/// </summary>
public sealed class WindowsEnvironmentProbe : IPlatformEnvironment
{
    public bool IsWindowsHost => OperatingSystem.IsWindows();

    public Version OsVersion => Environment.OSVersion.Version;

    public string ProcessArchitecture => RuntimeInformation.ProcessArchitecture.ToString();
}
