namespace NOXdock.Core.Abstractions;

/// <summary>
/// Read-only runtime host facts supplied by the active platform adapter.
/// </summary>
public interface IPlatformEnvironment
{
    bool IsWindowsHost { get; }

    Version OsVersion { get; }

    string ProcessArchitecture { get; }
}
