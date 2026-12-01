namespace NOXdock.Core.Notifications;

/// <summary>
/// Represents the OS permission state for reading system toast notifications.
/// </summary>
public enum NotificationAccessStatus
{
    Unknown = 0,
    Allowed = 1,
    Denied = 2,
    Unsupported = 3
}

/// <summary>
/// Provides live Windows notification alerts to the Dynamic Island without auto-dismissing OS toasts.
/// </summary>
public interface INotificationFeedProvider : IDisposable
{
    event Action<NotificationAlertItem>? NotificationReceived;

    event Action? NotificationsChanged;

    NotificationAccessStatus AccessStatus { get; }

    IReadOnlyList<NotificationAlertItem> CurrentNotifications { get; }

    Task<NotificationAccessStatus> RequestAccessAndStartAsync(CancellationToken cancellationToken = default);

    Task DismissNotificationAsync(uint id);

    Task ClearAllAsync();
}
