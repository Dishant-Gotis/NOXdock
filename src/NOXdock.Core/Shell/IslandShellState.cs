namespace NOXdock.Core.Shell;

/// <summary>
/// Exclusive presentation states owned by the NOXdock shell coordinator.
/// </summary>
public enum IslandShellState
{
    Collapsed = 0,
    Peek = 1,
    ExpandedHome = 2,
    ExpandedModule = 3,
    Settings = 4,
    Suspended = 5
}
