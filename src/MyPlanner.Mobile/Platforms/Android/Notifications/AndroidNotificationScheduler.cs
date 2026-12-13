using Android.App;
using Android.Content;
using Android.OS;
using Android.Provider;
using System.Runtime.Versioning;
using MyPlanner.Application.Notifications;
using MyPlanner.Domain.Notifications;
using AndroidApp = Android.App.Application;
using AndroidUri = Android.Net.Uri;

namespace MyPlanner.Mobile.AndroidPlatform;

/// <summary>Планирует системные напоминания через AlarmManager. Точность зависит от выданных разрешений.</summary>
public sealed class AndroidNotificationScheduler(TimeProvider time) : INotificationScheduler
{
    public const string ReminderAction = "com.myplanner.app.REMINDER";

    private static Context Context => AndroidApp.Context;

    public NotificationCapability GetCapability()
    {
        var context = Context;
        var canPost = NotificationPresenter.NotificationsEnabled(context);
        var alarms = (AlarmManager?)context.GetSystemService(Context.AlarmService);
        var exact = !OperatingSystem.IsAndroidVersionAtLeast(31) || (alarms?.CanScheduleExactAlarms() ?? false);
        var power = (PowerManager?)context.GetSystemService(Context.PowerService);
        var ignoresBattery = power?.IsIgnoringBatteryOptimizations(context.PackageName) ?? false;
        return new NotificationCapability(true, canPost, exact, ignoresBattery);
    }

    public async Task<bool> RequestPermissionAsync(CancellationToken cancellationToken)
    {
        if (!OperatingSystem.IsAndroidVersionAtLeast(33))
        {
            // До Android 13 разрешения на уведомления нет: действует только переключатель в настройках приложения.
            return NotificationPresenter.NotificationsEnabled(Context);
        }

        // Проверка версии повторяется внутри лямбды: анализатор платформ не переносит туда внешнюю.
        var status = await MainThread.InvokeOnMainThreadAsync(() => OperatingSystem.IsAndroidVersionAtLeast(33)
                ? Permissions.RequestAsync<PostNotificationsPermission>()
                : Task.FromResult(PermissionStatus.Granted))
            .ConfigureAwait(false);
        return status == PermissionStatus.Granted && NotificationPresenter.NotificationsEnabled(Context);
    }

    public void OpenExactAlarmSettings()
    {
        if (!OperatingSystem.IsAndroidVersionAtLeast(31))
        {
            return;
        }

        var intent = new Intent(Settings.ActionRequestScheduleExactAlarm, AndroidUri.Parse($"package:{Context.PackageName}"));
        StartSettings(intent);
    }

    public void OpenAppSettings()
    {
        var intent = new Intent(Settings.ActionApplicationDetailsSettings, AndroidUri.Parse($"package:{Context.PackageName}"));
        StartSettings(intent);
    }

    public Task ReplaceAsync(
        IReadOnlyList<PlannedNotification> notifications,
        NotificationPreferences preferences,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(notifications);
        ArgumentNullException.ThrowIfNull(preferences);

        var context = Context;
        var alarms = (AlarmManager?)context.GetSystemService(Context.AlarmService);
        if (alarms is null)
        {
            return Task.CompletedTask;
        }

        // Устаревшие будильники отменяются все: так выполненные и удалённые задачи не напомнят о себе.
        foreach (var old in AlarmStore.Load(context))
        {
            Cancel(context, alarms, old.Id);
        }

        var now = time.GetUtcNow();
        var canExact = !OperatingSystem.IsAndroidVersionAtLeast(31) || alarms.CanScheduleExactAlarms();
        var seen = new HashSet<int>();
        var kept = new List<StoredReminder>();
        foreach (var item in notifications)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (item.At <= now || !preferences.IsEnabled(item.Category) || !seen.Add(item.NumericId))
            {
                continue;
            }

            var stored = new StoredReminder(
                item.NumericId,
                item.Key,
                item.Category,
                item.At.ToUnixTimeMilliseconds(),
                item.Title,
                item.Body,
                item.Route,
                item.IsSilent);
            Schedule(context, alarms, stored, canExact);
            kept.Add(stored);
        }

        AlarmStore.Save(context, kept, new StoredDisplayPreferences(preferences.Sound, preferences.Vibration, preferences.HideOnLockScreen));
        return Task.CompletedTask;
    }

    public void ShowNow(PlannedNotification notification, NotificationPreferences preferences)
    {
        ArgumentNullException.ThrowIfNull(notification);
        ArgumentNullException.ThrowIfNull(preferences);

        if (!NotificationPresenter.NotificationsEnabled(Context))
        {
            return;
        }

        var stored = new StoredReminder(
            notification.NumericId,
            notification.Key,
            notification.Category,
            notification.At.ToUnixTimeMilliseconds(),
            notification.Title,
            notification.Body,
            notification.Route,
            notification.IsSilent);
        NotificationPresenter.Show(
            Context,
            stored,
            new StoredDisplayPreferences(preferences.Sound, preferences.Vibration, preferences.HideOnLockScreen));
    }

    private static void Schedule(Context context, AlarmManager alarms, StoredReminder reminder, bool canExact)
    {
        using var pending = AlarmIntent(context, reminder.Id, create: true)!;
        if (canExact)
        {
            alarms.SetExactAndAllowWhileIdle(AlarmType.RtcWakeup, reminder.AtUnixMs, pending);
        }
        else
        {
            // Без разрешения на точные будильники система может сдвинуть сигнал (Doze, оптимизация батареи).
            alarms.SetAndAllowWhileIdle(AlarmType.RtcWakeup, reminder.AtUnixMs, pending);
        }
    }

    private static void Cancel(Context context, AlarmManager alarms, int id)
    {
        using var pending = AlarmIntent(context, id, create: false);
        if (pending is not null)
        {
            alarms.Cancel(pending);
            pending.Cancel();
        }
    }

    private static PendingIntent? AlarmIntent(Context context, int id, bool create)
    {
        var intent = new Intent(context, typeof(AlarmReceiver))
            .SetAction(ReminderAction)!
            .SetData(AndroidUri.Parse($"{NotificationPresenter.DeepLinkScheme}://reminder/{id}"));
        var flags = PendingIntentFlags.Immutable | (create ? PendingIntentFlags.UpdateCurrent : PendingIntentFlags.NoCreate);
        return PendingIntent.GetBroadcast(context, id, intent, flags);
    }

    private static void StartSettings(Intent intent)
    {
        intent.AddFlags(ActivityFlags.NewTask);
        try
        {
            Context.StartActivity(intent);
        }
        catch (ActivityNotFoundException)
        {
            // На некоторых прошивках нужного экрана нет: открываем общие настройки приложения.
            var fallback = new Intent(Settings.ActionApplicationDetailsSettings, AndroidUri.Parse($"package:{Context.PackageName}"))
                .AddFlags(ActivityFlags.NewTask);
            Context.StartActivity(fallback);
        }
    }
}

/// <summary>Разрешение POST_NOTIFICATIONS (Android 13+) для запроса через Permissions API MAUI.</summary>
[SupportedOSPlatform("android33.0")]
internal sealed class PostNotificationsPermission : Permissions.BasePlatformPermission
{
    public override (string androidPermission, bool isRuntime)[] RequiredPermissions =>
        [(Android.Manifest.Permission.PostNotifications, true)];
}
