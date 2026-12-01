using NOXdock.Core.Shell;
using Xunit;

namespace NOXdock.Core.Tests;

public sealed class IslandShellCoordinatorTests
{
    [Fact]
    public void Coordinator_HandlesAllShellStatesAndSuspendResumeCorrectly()
    {
        var coordinator = new IslandShellCoordinator();
        Assert.Equal(IslandShellState.Collapsed, coordinator.CurrentState);

        coordinator.EnterPeek();
        Assert.Equal(IslandShellState.Peek, coordinator.CurrentState);

        coordinator.ExpandModule("music");
        Assert.Equal(IslandShellState.ExpandedModule, coordinator.CurrentState);
        Assert.Equal("music", coordinator.ActiveModuleId);

        coordinator.ExpandHome();
        Assert.Equal(IslandShellState.ExpandedHome, coordinator.CurrentState);
        Assert.Equal("home", coordinator.ActiveModuleId);

        coordinator.OpenSettings();
        Assert.Equal(IslandShellState.Settings, coordinator.CurrentState);

        coordinator.Collapse();
        coordinator.EnterPeek();
        coordinator.Suspend();
        Assert.Equal(IslandShellState.Suspended, coordinator.CurrentState);

        coordinator.Resume();
        Assert.Equal(IslandShellState.Peek, coordinator.CurrentState);
    }
}
