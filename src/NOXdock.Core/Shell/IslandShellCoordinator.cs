namespace NOXdock.Core.Shell;

/// <summary>
/// Coordinates valid state transitions across all <see cref="IslandShellState"/> modes.
/// </summary>
public sealed class IslandShellCoordinator
{
    private IslandShellState _stateBeforeSuspend = IslandShellState.Collapsed;

    public IslandShellState CurrentState { get; private set; } = IslandShellState.Collapsed;

    public string ActiveModuleId { get; private set; } = "home";

    public event Action<IslandShellState>? StateChanged;

    public void EnterPeek()
    {
        if (CurrentState == IslandShellState.Suspended)
        {
            return;
        }

        SetState(IslandShellState.Peek);
    }

    public void ExpandHome()
    {
        ActiveModuleId = "home";
        SetState(IslandShellState.ExpandedHome);
    }

    public void ExpandModule(string moduleId)
    {
        if (string.IsNullOrWhiteSpace(moduleId))
        {
            ExpandHome();
            return;
        }

        ActiveModuleId = moduleId;
        SetState(moduleId == "home" ? IslandShellState.ExpandedHome : IslandShellState.ExpandedModule);
    }

    public void OpenSettings() => SetState(IslandShellState.Settings);

    public void Collapse()
    {
        if (CurrentState == IslandShellState.Suspended)
        {
            _stateBeforeSuspend = IslandShellState.Collapsed;
            return;
        }

        SetState(IslandShellState.Collapsed);
    }

    public void Suspend()
    {
        if (CurrentState == IslandShellState.Suspended)
        {
            return;
        }

        _stateBeforeSuspend = CurrentState is IslandShellState.ExpandedHome or IslandShellState.ExpandedModule
            ? IslandShellState.Collapsed
            : CurrentState;
        SetState(IslandShellState.Suspended);
    }

    public void Resume()
    {
        if (CurrentState != IslandShellState.Suspended)
        {
            return;
        }

        SetState(_stateBeforeSuspend);
    }

    private void SetState(IslandShellState next)
    {
        if (CurrentState == next)
        {
            return;
        }

        CurrentState = next;
        StateChanged?.Invoke(next);
    }
}
