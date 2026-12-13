using System.Globalization;
using MyPlanner.Domain.Career;
using MyPlanner.Domain.Finance;
using MyPlanner.Domain.Goals;
using MyPlanner.Domain.Habits;
using MyPlanner.Domain.People;
using MyPlanner.Domain.Personal;
using MyPlanner.Domain.Planning;
using MyPlanner.Domain.Prayer;
using MyPlanner.Domain.Scheduling;
using MyPlanner.Domain.Study;
using MyPlanner.Domain.Time;
using MyPlanner.Domain.Worship;

namespace MyPlanner.Domain.Notifications;

/// <summary>Все данные, из которых строятся напоминания.</summary>
public sealed record ReminderSources
{
    public IReadOnlyList<PlanTask> Tasks { get; init; } = [];

    public IReadOnlyList<CalendarEvent> Events { get; init; } = [];

    public IReadOnlyList<ScheduledPrayer> Prayers { get; init; } = [];

    public IReadOnlyList<RamadanPlan> Ramadan { get; init; } = [];

    public IReadOnlyList<Semester> Semesters { get; init; } = [];

    public IReadOnlyList<Subject> Subjects { get; init; } = [];

    public IReadOnlyList<ClassSlot> Classes { get; init; } = [];

    public IReadOnlyList<ClassChange> ClassChanges { get; init; } = [];

    public IReadOnlyList<StudyItem> StudyItems { get; init; } = [];

    public IReadOnlyList<Person> People { get; init; } = [];

    public IReadOnlyList<Habit> Habits { get; init; } = [];

    public IReadOnlyList<Goal> Goals { get; init; } = [];

    public IReadOnlyList<JobApplication> Applications { get; init; } = [];

    public IReadOnlyList<RecurringPayment> Payments { get; init; } = [];

    public Preferences Personal { get; init; } = new();
}

/// <summary>
/// Чистый расчёт будущих напоминаний на ближайшие дни. Выполненное, удалённое и прошедшее не попадает в список,
/// поэтому замена всех системных будильников этим списком отменяет устаревшие напоминания.
/// </summary>
public static class ReminderPlanner
{
    public const int HorizonDays = 7;

    /// <summary>Android ограничивает число будильников одного приложения, поэтому берутся только ближайшие.</summary>
    public const int MaxNotifications = 200;

    public static IReadOnlyList<PlannedNotification> Plan(
        ReminderSources sources,
        NotificationPreferences preferences,
        DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(sources);
        ArgumentNullException.ThrowIfNull(preferences);

        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(now, AppTimeZone.Zone).DateTime);
        var days = Enumerable.Range(0, HorizonDays + 1).Select(today.AddDays).ToArray();
        var until = now.AddDays(HorizonDays);

        return Tasks(sources)
            .Concat(Events(sources, preferences, days))
            .Concat(Prayers(sources, preferences))
            .Concat(Ramadan(sources))
            .Concat(Classes(sources, preferences, days))
            .Concat(StudyDeadlines(sources, preferences))
            .Concat(Birthdays(sources, preferences, today))
            .Concat(Habits(sources, preferences, days))
            .Concat(Sleep(sources, days))
            .Concat(Goals(sources, preferences))
            .Concat(Career(sources, preferences))
            .Concat(Payments(sources, preferences))
            .Where(n => preferences.IsEnabled(n.Category) && n.At > now && n.At <= until)
            .DistinctBy(n => n.Key)
            .OrderBy(n => n.At)
            .Take(MaxNotifications)
            .Select(n => n with { IsSilent = IsSilent(n, preferences) })
            .ToArray();
    }

    private static bool IsSilent(PlannedNotification notification, NotificationPreferences preferences)
    {
        var local = TimeZoneInfo.ConvertTime(notification.At, AppTimeZone.Zone);
        return preferences.IsQuiet(TimeOnly.FromDateTime(local.DateTime))
            && !preferences.QuietExceptions.Contains(notification.Category);
    }

    private static IEnumerable<PlannedNotification> Tasks(ReminderSources sources) =>
        from task in sources.Tasks
        where task.Status != PlanStatus.Done && !task.IsArchived && !task.IsDeleted
        let at = TaskRules.ReminderAt(task)
        where at is not null
        select Create($"task:{task.Id:N}", ReminderCategory.Task, at.Value, "Задача", task.Details.Title, "tasks");

    private static IEnumerable<PlannedNotification> Events(
        ReminderSources sources, NotificationPreferences preferences, DateOnly[] days) =>
        Schedule.Occurrences(sources.Events, days[0], days[^1]).Select(o => Create(
            $"event:{o.EventId:N}:{Stamp(o.Start)}",
            ReminderCategory.Event,
            o.Start.AddMinutes(-preferences.EventLeadMinutes),
            "Скоро событие",
            $"{o.Title} в {Clock(o.Start)}",
            "calendar"));

    private static IEnumerable<PlannedNotification> Prayers(ReminderSources sources, NotificationPreferences preferences)
    {
        foreach (var prayer in sources.Prayers.Where(p => PrayerNames.Obligatory.Contains(p.Name)))
        {
            var local = TimeZoneInfo.ConvertTime(prayer.At, AppTimeZone.Zone).DateTime;
            var name = PrayerNames.DisplayName(prayer.Name);
            var isJumuah = preferences.JumuahReminder
                && prayer.Name == PrayerName.Dhuhr
                && prayer.Date.DayOfWeek == DayOfWeek.Friday;

            yield return new PlannedNotification(
                $"prayer:{prayer.Date.DayNumber}:{prayer.Name}",
                ReminderCategory.Prayer,
                prayer.At.AddMinutes(-preferences.PrayerLeadMinutes),
                isJumuah ? "Джума-намаз" : name,
                $"{name} в {Clock(local)}",
                "prayer",
                IsSilent: false);
        }
    }

    private static IEnumerable<PlannedNotification> Ramadan(ReminderSources sources)
    {
        foreach (var plan in sources.Ramadan)
        {
            foreach (var prayer in sources.Prayers.Where(p => plan.Contains(p.Date)))
            {
                var local = TimeZoneInfo.ConvertTime(prayer.At, AppTimeZone.Zone).DateTime;
                var note = plan.IsConfirmed ? string.Empty : " (даты Рамадана предварительные)";
                if (prayer.Name == PrayerName.Fajr)
                {
                    yield return new PlannedNotification(
                        $"suhoor:{prayer.Date.DayNumber}",
                        ReminderCategory.Ramadan,
                        prayer.At.AddMinutes(-plan.SuhoorLeadMinutes),
                        "Сухур",
                        $"Фаджр в {Clock(local)}{note}",
                        "ramadan",
                        IsSilent: false);
                }
                else if (prayer.Name == PrayerName.Maghrib)
                {
                    yield return new PlannedNotification(
                        $"iftar:{prayer.Date.DayNumber}",
                        ReminderCategory.Ramadan,
                        prayer.At.AddMinutes(-plan.IftarLeadMinutes),
                        "Ифтар",
                        $"Магриб в {Clock(local)}{note}",
                        "ramadan",
                        IsSilent: false);
                }
            }
        }
    }

    private static IEnumerable<PlannedNotification> Classes(
        ReminderSources sources, NotificationPreferences preferences, DateOnly[] days)
    {
        foreach (var date in days)
        {
            var classes = Timetable.On(date, sources.Semesters, sources.Subjects, sources.Classes, sources.ClassChanges)
                .Where(c => !c.IsCancelled)
                .ToArray();
            if (classes.Length > 0)
            {
                var list = string.Join(", ", classes.Select(c => $"{c.Start.ToString("HH:mm", CultureInfo.InvariantCulture)} {c.Subject}"));
                yield return Create(
                    $"classes:{date.DayNumber}", ReminderCategory.Class, date.ToDateTime(preferences.MorningTime),
                    "Пары сегодня", list, "study");
            }
        }
    }

    private static IEnumerable<PlannedNotification> StudyDeadlines(ReminderSources sources, NotificationPreferences preferences) =>
        sources.StudyItems.Where(i => !i.IsDone).Select(i => Create(
            $"study:{i.Id:N}", ReminderCategory.Study, i.Due.AddDays(-1).ToDateTime(preferences.MorningTime),
            "Завтра учебный срок", i.Title, "study"));

    private static IEnumerable<PlannedNotification> Birthdays(
        ReminderSources sources, NotificationPreferences preferences, DateOnly today)
    {
        foreach (var person in sources.People)
        {
            var date = person.Next(today);
            yield return Create(
                $"birthday:{person.Id:N}:{date.Year}", ReminderCategory.Birthday, date.ToDateTime(preferences.MorningTime),
                "День рождения сегодня", person.Name, "people");

            if (person.RemindDaysBefore > 0)
            {
                yield return Create(
                    $"birthday-before:{person.Id:N}:{date.Year}", ReminderCategory.Birthday,
                    date.AddDays(-person.RemindDaysBefore).ToDateTime(preferences.MorningTime),
                    "Скоро день рождения", $"{person.Name} — {date.ToString("dd.MM", CultureInfo.InvariantCulture)}", "people");
            }
        }
    }

    private static IEnumerable<PlannedNotification> Habits(
        ReminderSources sources, NotificationPreferences preferences, DateOnly[] days) =>
        from date in days
        let pending = sources.Habits.Count(h => !h.IsAvoid && h.IsScheduled(date) && !h.IsMarked(date))
        where pending > 0
        select Create(
            $"habits:{date.DayNumber}", ReminderCategory.Habit, date.ToDateTime(preferences.EveningTime),
            "Привычки", string.Create(CultureInfo.InvariantCulture, $"Осталось отметить: {pending}"), "habits");

    private static IEnumerable<PlannedNotification> Sleep(ReminderSources sources, DateOnly[] days) =>
        days.Select(date => Create(
            $"sleep:{date.DayNumber}", ReminderCategory.Sleep,
            date.ToDateTime(sources.Personal.Bedtime).AddMinutes(-sources.Personal.WindDownMinutes),
            "Пора готовиться ко сну", $"Отбой в {sources.Personal.Bedtime.ToString("HH:mm", CultureInfo.InvariantCulture)}", "sleep"));

    private static IEnumerable<PlannedNotification> Goals(ReminderSources sources, NotificationPreferences preferences) =>
        sources.Goals
            .Where(g => !g.IsCarried && g.Progress(sources.Tasks) < g.Target)
            .Select(g => Create(
                $"goal:{g.Id:N}", ReminderCategory.Goal, g.PeriodEnd.ToDateTime(preferences.MorningTime),
                "Сегодня заканчивается срок цели", g.Title, "goals"));

    private static IEnumerable<PlannedNotification> Career(ReminderSources sources, NotificationPreferences preferences) =>
        from application in sources.Applications
        where !application.IsClosed && application.FollowUpOn is not null
        select Create(
            $"career:{application.Id:N}", ReminderCategory.Career,
            application.FollowUpOn!.Value.ToDateTime(preferences.MorningTime),
            "Напомнить о себе", $"{application.Company}: {application.NextStep ?? application.Position}", "career");

    /// <summary>Сумма не показывается: уведомление не должно обходить скрытие баланса.</summary>
    private static IEnumerable<PlannedNotification> Payments(ReminderSources sources, NotificationPreferences preferences)
    {
        foreach (var payment in sources.Payments.Where(p => p.IsActive))
        {
            var due = payment.NextDue();
            var day = due.ToString("dd.MM", CultureInfo.InvariantCulture);
            yield return Create(
                $"payment:{payment.Id:N}:{due.DayNumber}", ReminderCategory.Payment,
                due.ToDateTime(preferences.MorningTime), "Сегодня срок оплаты", payment.Name, "finance/recurring");

            if (payment.ReminderDaysBefore > 0)
            {
                yield return Create(
                    $"payment-before:{payment.Id:N}:{due.DayNumber}", ReminderCategory.Payment,
                    due.AddDays(-payment.ReminderDaysBefore).ToDateTime(preferences.MorningTime),
                    "Скоро оплата", $"{payment.Name} — {day}", "finance/recurring");
            }
        }
    }

    private static PlannedNotification Create(
        string key, ReminderCategory category, DateTime local, string title, string body, string route) =>
        new(key, category, AppTimeZone.ToOffset(local), title, body, route, IsSilent: false);

    private static string Stamp(DateTime value) => value.ToString("yyyyMMddHHmm", CultureInfo.InvariantCulture);

    private static string Clock(DateTime value) => value.ToString("HH:mm", CultureInfo.InvariantCulture);
}
