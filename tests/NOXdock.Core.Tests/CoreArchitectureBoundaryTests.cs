using NOXdock.Core.Modules;
using NOXdock.Core.Shell;
using Xunit;

namespace NOXdock.Core.Tests;

public sealed class CoreArchitectureBoundaryTests
{
    [Fact]
    public void CoreAssembly_DoesNotReferenceUiOrPlatformAssemblies()
    {
        string[] referencedNames =
        [
            .. typeof(IslandShellState).Assembly
                .GetReferencedAssemblies()
                .Select(a => a.Name)
                .OfType<string>()
        ];

        Assert.DoesNotContain(
            referencedNames,
            name => name.StartsWith("Avalonia", StringComparison.OrdinalIgnoreCase)
                 || name.StartsWith("NOXdock.", StringComparison.OrdinalIgnoreCase)
                 || name.StartsWith("Microsoft.Windows", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void IslandShellState_ContainsExpectedExclusiveStates()
    {
        var values = Enum.GetValues<IslandShellState>();

        Assert.Equal(6, values.Length);
        Assert.Contains(IslandShellState.Collapsed, values);
        Assert.Contains(IslandShellState.Peek, values);
        Assert.Contains(IslandShellState.ExpandedHome, values);
        Assert.Contains(IslandShellState.ExpandedModule, values);
        Assert.Contains(IslandShellState.Settings, values);
        Assert.Contains(IslandShellState.Suspended, values);
    }

    [Fact]
    public void ModuleDescriptor_PreservesMetadataAndSafeDefaults()
    {
        var descriptor = new ModuleDescriptor(
            Id: "focus",
            DisplayName: "Focus",
            IconKey: "timer",
            DefaultOrder: 2,
            EnabledByDefault: true);

        Assert.Equal("focus", descriptor.Id);
        Assert.False(descriptor.ContributesHomeCard);
        Assert.False(descriptor.ContributesPeek);
    }
}
