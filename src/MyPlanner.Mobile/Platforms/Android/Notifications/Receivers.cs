using Android.App;
using Android.App.Job;
using Android.Content;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using MyPlanner.Application.Integration;
using MyPlanner.Application.Notifications;
using MyPlanner.Application.Records;
using MyPlanner.Domain.Notifications;

namespace MyPlanner.Mobile.AndroidPlatform;

/// <summary>Срабатывание будильника: показывает уведомление и записывает его в историю приложения.</summary>
[BroadcastReceiver(Enabled = true, Exported = false)]
public sealed class AlarmReceiver : BroadcastReceiver
{
    /// <summary>Уведомление, опоздавшее больше чем на это время (например, из-за Doze), уже не актуально.</summary>
    private static readonly TimeSpan MaxLateness = TimeSpan.FromHours(3);

    public override void OnReceive(Context? context, Intent? intent)
    {
        if (context is null || intent?.Action != AndroidNotificationScheduler.ReminderAction)
        {
            return;
        }

        if (!int.TryParse(intent.Data?.LastPathSegment, out var id))
        {
            return;
        }

        var reminder = AlarmStore.Find(context, id);
        if (reminder is null)
        {
            // Напоминание уже отменено при перепланировании.
            return;
        }

        var now = DateTimeOffset.UtcNow;
        var late = now - DateTimeOffset.FromUnixTimeMilliseconds(reminder.AtUnixMs);
        AlarmStore.Remove(context, id);
        if (late > MaxLateness)
        {
            return;
        }

        var display = AlarmStore.DisplayPreferences(context);
        if (NotificationPresenter.NotificationsEnabled(context))
        {
            NotificationPresenter.Show(context, reminder, display);
        }

        var pending = GoAsync();
        _ = Task.Run(async () =>
        {
            try
            {
                var store = IPlatformApplication.Current?.Services.GetService<IDocumentStore>();
                if (store is not null)
                {
                    var record = NotificationRecord.From(reminder.Key, reminder.Category, reminder.Title, reminder.Body, now);
                    await store.SaveAsync([record], CancellationToken.None).ConfigureAwait(false);
                }
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                // История вторична: уведомление уже показано. Содержимое напоминания в лог не пишется.
                Log(ex);
            }
            finally
            {
                pending?.Finish();
            }
        });
    }

    private static void Log(Exception ex)
    {
        var logger = IPlatformApplication.Current?.Services.GetService<ILoggerFactory>()?.CreateLogger<AlarmReceiver>();
        if (logger is not null)
        {
            BackgroundLog.HistorySaveFailed(logger, ex);
        }
    }
}

/// <summary>
/// Перезагрузка, смена времени или часового пояса, обновление приложения, изменение разрешения на точные будильники:
/// во всех случаях будильники пересчитываются. Получатель экспортирован, потому что системные рассылки доставляются
/// надёжнее; пересчёт идемпотентен и не принимает данных от отправителя.
/// </summary>
[BroadcastReceiver(Enabled = true, Exported = true)]
[IntentFilter(new[]
{
    Intent.ActionBootCompleted,
    Intent.ActionTimeChanged,
    Intent.ActionTimezoneChanged,
    Intent.ActionMyPackageReplaced,
    "android.app.action.SCHEDULE_EXACT_ALARM_PERMISSION_STATE_CHANGED",
})]
public sealed class RescheduleReceiver : BroadcastReceiver
{
    private static readonly HashSet<string> Allowed = new(StringComparer.Ordinal)
    {
        Intent.ActionBootCompleted,
        Intent.ActionTimeChanged,
        Intent.ActionTimezoneChanged,
        Intent.ActionMyPackageReplaced,
        "android.app.action.SCHEDULE_EXACT_ALARM_PERMISSION_STATE_CHANGED",
    };

    public override void OnReceive(Context? context, Intent? intent)
    {
        if (context is null || intent?.Action is null || !Allowed.Contains(intent.Action))
        {
            return;
        }

        var pending = GoAsync();
        _ = Task.Run(async () =>
        {
            try
            {
                await BackgroundWork.RescheduleAsync(refreshNetwork: false, CancellationToken.None).ConfigureAwait(false);
                BackgroundRefreshJob.Schedule(context);
            }
            finally
            {
                pending?.Finish();
            }
        });
    }
}

internal static class BackgroundLog
{
    public static readonly Action<ILogger, Exception?> HistorySaveFailed =
        LoggerMessage.Define(LogLevel.Warning, new EventId(1, nameof(HistorySaveFailed)), "Не удалось сохранить запись истории уведомлений");

    public static readonly Action<ILogger, string, Exception?> RescheduleFailed =
        LoggerMessage.Define<string>(LogLevel.Warning, new EventId(2, nameof(RescheduleFailed)), "Фоновое перепланирование не выполнено: {Code}");

    public static readonly Action<ILogger, Exception?> JobFailed =
        LoggerMessage.Define(LogLevel.Warning, new EventId(3, nameof(JobFailed)), "Фоновая задача завершилась с ошибкой");
}

/// <summary>Общие операции, которые выполняют получатели и фоновая задача.</summary>
internal static class BackgroundWork
{
    public static async Task RescheduleAsync(bool refreshNetwork, CancellationToken cancellationToken)
    {
        var services = IPlatformApplication.Current?.Services;
        if (services is null)
        {
            return;
        }

        var logger = services.GetService<ILoggerFactory>()?.CreateLogger("MyPlanner.Background");
        try
        {
            if (refreshNetwork)
            {
                // Обновление кэша: ошибка сети не мешает пересчёту напоминаний по уже сохранённым данным.
                var connected = services.GetRequiredService<ConnectedService>();
                var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, MyPlanner.Domain.Time.AppTimeZone.Zone).DateTime);
                _ = await connected.GetWeatherAsync(forceRefresh: true, cancellationToken).ConfigureAwait(false);
                _ = await connected.GetPrayerDaysAsync(today, 8, forceRefresh: true, cancellationToken).ConfigureAwait(false);
            }

            var reminders = services.GetRequiredService<ReminderService>();
            var result = await reminders.RescheduleAsync(cancellationToken).ConfigureAwait(false);
            if (result.IsFailure)
            {
                if (logger is not null)
                {
                    BackgroundLog.RescheduleFailed(logger, result.Error.Code, null);
                }
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException and not OutOfMemoryException)
        {
            if (logger is not null)
            {
                BackgroundLog.JobFailed(logger, ex);
            }
        }
    }
}

/// <summary>
/// Периодическая фоновая задача: раз в час при наличии сети обновляет погоду и расписание намаза и пересчитывает напоминания.
/// Используется JobScheduler платформы (без новой зависимости WorkManager); задача переживает перезагрузку.
/// </summary>
[Service(Permission = "android.permission.BIND_JOB_SERVICE", Exported = true)]
public sealed class BackgroundRefreshJob : JobService
{
    private const int JobId = 7301;
    private CancellationTokenSource? _cts;

    public static void Schedule(Context context)
    {
        var scheduler = (JobScheduler?)context.GetSystemService(Context.JobSchedulerService);
        if (scheduler is null || scheduler.GetPendingJob(JobId) is not null)
        {
            return;
        }

        using var component = new ComponentName(context, Java.Lang.Class.FromType(typeof(BackgroundRefreshJob)));
        using var builder = new JobInfo.Builder(JobId, component)
            .SetRequiredNetworkType(NetworkType.Any)!
            .SetPersisted(true)!
            .SetPeriodic((long)TimeSpan.FromHours(1).TotalMilliseconds)!;
        scheduler.Schedule(builder.Build()!);
    }

    public override bool OnStartJob(JobParameters? @params)
    {
        _cts?.Dispose();
        _cts = new CancellationTokenSource(TimeSpan.FromMinutes(2));
        var token = _cts.Token;
        _ = Task.Run(async () =>
        {
            try
            {
                await BackgroundWork.RescheduleAsync(refreshNetwork: true, token).ConfigureAwait(false);
            }
            finally
            {
                JobFinished(@params, false);
            }
        });
        return true;
    }

    public override bool OnStopJob(JobParameters? @params)
    {
        _cts?.Cancel();
        return true;
    }
}
