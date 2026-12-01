namespace NOXdock.Core.Notifications;

/// <summary>
/// Immutable snapshot of a Windows toast notification surfaced in the Dynamic Island.
/// </summary>
public sealed record NotificationAlertItem(
    uint Id,
    string AppName,
    string Title,
    string Body,
    DateTimeOffset ReceivedAt);
