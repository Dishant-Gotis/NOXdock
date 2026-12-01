using System.Collections.Concurrent;
using NOXdock.Core.Notifications;
using Windows.Foundation.Metadata;
using Windows.UI.Notifications;
using Windows.UI.Notifications.Management;

namespace NOXdock.Platform.Windows.Notifications;

/// <summary>
/// WinRT <see cref="UserNotificationListener"/> adapter surfacing Windows toast alerts
/// to NOXdock without auto-dismissing OS notifications.
/// </summary>
public sealed class WindowsNotificationFeedProvider : INotificationFeedProvider
{
    private readonly ConcurrentDictionary<uint, NotificationAlertItem> _known = new();
    private UserNotificationListener? _listener;
    private bool _disposed;

    public event Action<NotificationAlertItem>? NotificationReceived;

    public event Action? NotificationsChanged;

    public NotificationAccessStatus AccessStatus { get; private set; } = NotificationAccessStatus.Unknown;

    public IReadOnlyList<NotificationAlertItem> CurrentNotifications =>
        [.. _known.Values.OrderByDescending(n => n.ReceivedAt).Take(25)];

    public async Task<NotificationAccessStatus> RequestAccessAndStartAsync(CancellationToken cancellationToken = default)
    {
        if (_disposed)
        {
            return AccessStatus;
        }

        try
        {
            if (!ApiInformation.IsTypePresent("Windows.UI.Notifications.Management.UserNotificationListener"))
            {
                AccessStatus = NotificationAccessStatus.Unsupported;
                return AccessStatus;
            }

            _listener = UserNotificationListener.Current;
            var status = await _listener.RequestAccessAsync().AsTask(cancellationToken).ConfigureAwait(false);
            AccessStatus = status switch
            {
                UserNotificationListenerAccessStatus.Allowed => NotificationAccessStatus.Allowed,
                UserNotificationListenerAccessStatus.Denied => NotificationAccessStatus.Denied,
                UserNotificationListenerAccessStatus.Unspecified => throw new NotImplementedException(),
                _ => NotificationAccessStatus.Denied
            };

            if (AccessStatus == NotificationAccessStatus.Allowed)
            {
                _listener.NotificationChanged += OnListenerNotificationChangedAsync;
                await RefreshNotificationsAsync(emitNewEvents: false).ConfigureAwait(false);
            }
        }
        catch (Exception)
        {
            AccessStatus = NotificationAccessStatus.Unsupported;
        }

        return AccessStatus;
    }

    public Task DismissNotificationAsync(uint id)
    {
        _known.TryRemove(id, out _);
        try
        {
            _listener?.RemoveNotification(id);
        }
        catch (Exception)
        {
        }

        NotificationsChanged?.Invoke();
        return Task.CompletedTask;
    }

    public Task ClearAllAsync()
    {
        _known.Clear();
        try
        {
            _listener?.ClearNotifications();
        }
        catch (Exception)
        {
        }

        NotificationsChanged?.Invoke();
        return Task.CompletedTask;
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _listener?.NotificationChanged -= OnListenerNotificationChangedAsync;
        _listener = null;
    }

    private async void OnListenerNotificationChangedAsync(UserNotificationListener sender, UserNotificationChangedEventArgs args)
    {
        if (_disposed)
        {
            return;
        }

        await RefreshNotificationsAsync(emitNewEvents: true).ConfigureAwait(false);
    }

    private async Task RefreshNotificationsAsync(bool emitNewEvents)
    {
        if (_listener is null || _disposed)
        {
            return;
        }

        try
        {
            var items = await _listener.GetNotificationsAsync(NotificationKinds.Toast).AsTask().ConfigureAwait(false);
            var activeIds = new HashSet<uint>();

            foreach (var notification in items)
            {
                activeIds.Add(notification.Id);
                var mapped = MapNotification(notification);
                bool isNew = _known.TryAdd(notification.Id, mapped);
                if (!isNew)
                {
                    _known[notification.Id] = mapped;
                }
                else if (emitNewEvents)
                {
                    NotificationReceived?.Invoke(mapped);
                }
            }

            foreach (uint existingId in _known.Keys)
            {
                if (!activeIds.Contains(existingId))
                {
                    _known.TryRemove(existingId, out _);
                }
            }

            NotificationsChanged?.Invoke();
        }
        catch (Exception)
        {
        }
    }

    private static NotificationAlertItem MapNotification(UserNotification notification)
    {
        string appName = "Windows";
        try
        {
            if (!string.IsNullOrWhiteSpace(notification.AppInfo?.DisplayInfo?.DisplayName))
            {
                appName = notification.AppInfo.DisplayInfo.DisplayName;
            }
        }
        catch (Exception)
        {
        }

        string title = appName;
        string body = string.Empty;

        try
        {
            var binding = notification.Notification?.Visual?.GetBinding(KnownNotificationBindings.ToastGeneric);
            var textElements = binding?.GetTextElements();
            if (textElements is { Count: > 0 })
            {
                title = textElements[0].Text;
                if (textElements.Count > 1)
                {
                    body = string.Join(" · ", textElements.Skip(1).Select(t => t.Text).Where(t => !string.IsNullOrWhiteSpace(t)));
                }
            }
        }
        catch (Exception)
        {
        }

        return new NotificationAlertItem(
            notification.Id,
            appName,
            string.IsNullOrWhiteSpace(title) ? appName : title,
            body,
            notification.CreationTime);
    }
}
