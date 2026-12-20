using Microsoft.Extensions.Logging;
using MyPlanner.Application.Device;
using MyPlanner.Application.Integration;
using MyPlanner.Application.Planning;
using MyPlanner.Application.Records;
using MyPlanner.Application.Services;
using MyPlanner.Domain.Career;
using MyPlanner.Domain.Common;
using MyPlanner.Domain.Finance;
using MyPlanner.Domain.Goals;
using MyPlanner.Domain.Habits;
using MyPlanner.Domain.Notifications;
using MyPlanner.Domain.People;
using MyPlanner.Domain.Planning;
using MyPlanner.Domain.Prayer;
using MyPlanner.Domain.Scheduling;
using MyPlanner.Domain.Study;
using MyPlanner.Domain.Time;
using MyPlanner.Domain.Worship;

namespace MyPlanner.Application.Notifications;

/// <summary>Собирает данные всех модулей, планирует напоминания и обновляет виджеты.</summary>
public sealed partial class ReminderService(
    RecordService records,
    ITaskStore tasks,
    ConnectedService connected,
    PinService pins,
    INotificationScheduler scheduler,
    IWidgetPublisher widgets,
    TimeProvider timeProvider,
    ILogger<ReminderService> logger)
{
    private static readonly DomainError PlanningError = new("reminders.failed", "Не удалось обновить напоминания.");

    public async Task<Result<NotificationPreferences>> GetPreferencesAsync(CancellationToken cancellationToken)
    {
        var list = await records.ListAsync<NotificationPreferences>(cancellationToken).ConfigureAwait(false);
        return list.IsSuccess
            ? Result.Ok(list.Value.Count > 0 ? list.Value[0] : new NotificationPreferences())
            : Result.Fail<NotificationPreferences>(list.Error);
    }

    /// <summary>
    /// Пересчитывает напоминания и передаёт их системе. Если какие-то данные прочитать не удалось,
    /// существующие будильники не трогаются, чтобы не отменить их по ошибке.
    /// </summary>
    public async Task<Result<IReadOnlyList<PlannedNotification>>> RescheduleAsync(CancellationToken cancellationToken)
    {
        try
        {
            var preferences = await GetPreferencesAsync(cancellationToken).ConfigureAwait(false);
            if (preferences.IsFailure)
            {
                return Result.Fail<IReadOnlyList<PlannedNotification>>(preferences.Error);
            }

            var sources = await LoadSourcesAsync(cancellationToken).ConfigureAwait(false);
            if (sources.IsFailure)
            {
                return Result.Fail<IReadOnlyList<PlannedNotification>>(sources.Error);
            }

            var now = timeProvider.GetUtcNow();
            var planned = ReminderPlanner.Plan(sources.Value, preferences.Value, now);
            await scheduler.ReplaceAsync(planned, preferences.Value, cancellationToken).ConfigureAwait(false);

            var isProtected = await pins.HasPinAsync(cancellationToken).ConfigureAwait(false);
            widgets.Publish(BuildWidgets(sources.Value, now, isProtected));
            return Result.Ok(planned);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            LogFailure(logger, ex);
            return Result.Fail<IReadOnlyList<PlannedNotification>>(PlanningError);
        }
    }

    private async Task<Result<ReminderSources>> LoadSourcesAsync(CancellationToken cancellationToken)
    {
        var errors = new List<DomainError>();

        async Task<IReadOnlyList<T>> LoadAsync<T>()
            where T : class, IDocument
        {
            var result = await records.ListAsync<T>(cancellationToken).ConfigureAwait(false);
            if (result.IsSuccess)
            {
                return result.Value;
            }

            errors.Add(result.Error);
            return [];
        }

        var personal = await records.GetPreferencesAsync(cancellationToken).ConfigureAwait(false);
        var sources = new ReminderSources
        {
            Tasks = await tasks.GetAllAsync(cancellationToken).ConfigureAwait(false),
            Events = await LoadAsync<CalendarEvent>().ConfigureAwait(false),
            Ramadan = await LoadAsync<RamadanPlan>().ConfigureAwait(false),
            Semesters = await LoadAsync<Semester>().ConfigureAwait(false),
            Subjects = await LoadAsync<Subject>().ConfigureAwait(false),
            Classes = await LoadAsync<ClassSlot>().ConfigureAwait(false),
            ClassChanges = await LoadAsync<ClassChange>().ConfigureAwait(false),
            StudyItems = await LoadAsync<StudyItem>().ConfigureAwait(false),
            People = await LoadAsync<Person>().ConfigureAwait(false),
            Habits = await LoadAsync<Habit>().ConfigureAwait(false),
            Goals = await LoadAsync<Goal>().ConfigureAwait(false),
            Applications = await LoadAsync<JobApplication>().ConfigureAwait(false),
            Payments = await LoadAsync<RecurringPayment>().ConfigureAwait(false),
        };

        if (personal.IsFailure)
        {
            errors.Add(personal.Error);
        }

        if (errors.Count > 0)
        {
            return Result.Fail<ReminderSources>(errors[0]);
        }

        // Расписание намаза берётся из кэша или сети; без него остальные напоминания всё равно планируются.
        var today = Today();
        var prayerDays = await connected
            .GetPrayerDaysAsync(today, ReminderPlanner.HorizonDays + 1, forceRefresh: false, cancellationToken)
            .ConfigureAwait(false);

        return Result.Ok(sources with
        {
            Personal = personal.Value,
            Prayers = prayerDays.IsSuccess ? prayerDays.Value.Value.SelectMany(d => d.Timeline).ToArray() : [],
        });
    }

    /// <summary>При включённом PIN-коде виджеты показывают только количество, без названий.</summary>
    private WidgetSnapshot BuildWidgets(ReminderSources sources, DateTimeOffset now, bool isProtected)
    {
        var today = Today();
        var open = sources.Tasks
            .Where(t => t.Status != PlanStatus.Done && !t.IsArchived && !t.IsDeleted && t.Details.DueDate <= today)
            .OrderByDescending(t => t.Details.Priority)
            .ToArray();
        var taskText = open.Length == 0
            ? "На сегодня задач нет"
            : isProtected
                ? FormattableString.Invariant($"Задач на сегодня: {open.Length}")
                : string.Join('\n', open.Take(4).Select(t => $"• {t.Details.Title}"));

        var next = PrayerTimeline.FindNext(now, sources.Prayers);
        var prayerText = next is null
            ? "Откройте приложение, чтобы загрузить расписание"
            : FormattableString.Invariant($"{PrayerNames.DisplayName(next.Name)} — {Local(next.At):HH:mm}, {Local(next.At):dd.MM}");

        var occurrences = Schedule.Occurrences(sources.Events, today, today)
            .Select(o => (o.Start, o.Title));
        var classes = Timetable.On(today, sources.Semesters, sources.Subjects, sources.Classes, sources.ClassChanges)
            .Where(c => !c.IsCancelled)
            .Select(c => (Start: today.ToDateTime(c.Start), Title: c.Subject));
        var day = occurrences.Concat(classes).OrderBy(x => x.Start).Take(5).ToArray();
        var scheduleText = day.Length == 0
            ? "На сегодня расписание пусто"
            : isProtected
                ? FormattableString.Invariant($"Пунктов в расписании: {day.Length}")
                : string.Join('\n', day.Select(x => FormattableString.Invariant($"{x.Start:HH:mm} {x.Title}")));

        // Виджет не обновляется сам, поэтому дата данных всегда видна.
        var stamp = FormattableString.Invariant($"Обновлено {Local(now):dd.MM HH:mm}");
        var progress = TaskViews.Progress(sources.Tasks, today, utc => DateOnly.FromDateTime(Local(utc)));
        return new WidgetSnapshot(
            $"{taskText}\n{stamp}", $"{prayerText}\n{stamp}", $"{scheduleText}\n{stamp}", progress.Done, progress.Total, stamp);
    }

    private DateOnly Today() => DateOnly.FromDateTime(Local(timeProvider.GetUtcNow()));

    private static DateTime Local(DateTimeOffset value) => TimeZoneInfo.ConvertTime(value, AppTimeZone.Zone).DateTime;

    [LoggerMessage(Level = LogLevel.Error, EventId = 4001, Message = "Не удалось перепланировать напоминания")]
    private static partial void LogFailure(ILogger logger, Exception exception);
}
