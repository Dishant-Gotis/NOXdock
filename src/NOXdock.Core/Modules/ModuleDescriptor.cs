namespace NOXdock.Core.Modules;

/// <summary>
/// Immutable metadata describing a registered NOXdock feature module.
/// </summary>
public sealed record ModuleDescriptor(
    string Id,
    string DisplayName,
    string IconKey,
    int DefaultOrder,
    bool EnabledByDefault,
    bool ContributesHomeCard = false,
    bool ContributesPeek = false);
