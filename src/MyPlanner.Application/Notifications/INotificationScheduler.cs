using MyPlanner.Domain.Notifications;

namespace MyPlanner.Application.Notifications;

/// <summary>Что разрешено системой прямо сейчас — для диагностики в интерфейсе.</summary>
public sealed record NotificationCapability(
    bool IsSupported,
    bool CanPost,
    bool CanScheduleExact,
    bool IgnoresBatteryOptimizations);

/// <summary>Системные уведомления платформы.</summary>
public interface INotificationScheduler
{
    NotificationCapability GetCapability();

    Task<bool> RequestPermissionAsync(CancellationToken cancellationToken);

    void OpenExactAlarmSettings();

    void OpenAppSettings();

    /// <summary>Заменяет весь набор запланированных напоминаний: отсутствующие в списке отменяются.</summary>
    Task ReplaceAsync(
        IReadOnlyList<PlannedNotification> notifications,
        NotificationPreferences preferences,
        CancellationToken cancellationToken);

    void ShowNow(PlannedNotification notification, NotificationPreferences preferences);
}

public sealed class UnsupportedNotificationScheduler : INotificationScheduler
{
    public NotificationCapability GetCapability() => new(false, false, false, false);

    public Task<bool> RequestPermissionAsync(CancellationToken cancellationToken) => Task.FromResult(false);

    public void OpenExactAlarmSettings()
    {
    }

    public void OpenAppSettings()
    {
    }

    public Task ReplaceAsync(
        IReadOnlyList<PlannedNotification> notifications,
        NotificationPreferences preferences,
        CancellationToken cancellationToken) => Task.CompletedTask;

    public void ShowNow(PlannedNotification notification, NotificationPreferences preferences)
    {
    }
}
