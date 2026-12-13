using MyPlanner.Domain.Fitness;
using MyPlanner.Domain.Goals;
using MyPlanner.Domain.Habits;
using MyPlanner.Domain.Planning;
using MyPlanner.Domain.Scheduling;
using MyPlanner.Domain.Sleep;
using MyPlanner.Domain.Study;
using MyPlanner.Domain.Time;

namespace MyPlanner.Domain.Analytics;

public sealed record AnalyticsInput(
    DateOnly Today,
    GoalPeriod Period,
    IReadOnlyList<PlanTask> Tasks,
    IReadOnlyList<FocusSession> Focus,
    IReadOnlyList<StudySession> Study,
    IReadOnlyList<Habit> Habits,
    IReadOnlyList<Goal> Goals,
    IReadOnlyList<SleepEntry> Sleep,
    IReadOnlyList<Workout> Workouts,
    IReadOnlyList<CalendarEvent> Events,
    AnalyticsSettings Settings);

/// <summary>Один столбец графика: день, неделя или месяц. Null — данных нет, а не ноль.</summary>
public sealed record BucketStats(
    string Label,
    DateOnly From,
    DateOnly To,
    int TasksDone,
    int FocusMinutes,
    int StudyMinutes,
    int ProgrammingMinutes,
    int HabitsDone,
    int HabitsPlanned,
    int? SleepAverageMinutes,
    int Workouts);

public sealed record AnalyticsReport(
    DateOnly From,
    DateOnly To,
    IReadOnlyList<BucketStats> Buckets,
    IReadOnlyDictionary<string, int> FocusByCategory,
    int BreakMinutes,
    int TasksDueDone,
    int TasksDueTotal,
    int GoalsDone,
    int GoalsTotal,
    int? SleepAverageMinutes,
    int SleepDays,
    int DayLoadMinutes,
    int? Index,
    IReadOnlyDictionary<DateOnly, int> TaskActivity)
{
    /// <summary>Задачи, по которым есть и оценка, и записанное время: только их можно сравнивать.</summary>
    public int PlanFactTasks { get; init; }

    public int PlannedTaskMinutes { get; init; }

    public int ActualTaskMinutes { get; init; }

    public int TasksDone => Buckets.Sum(b => b.TasksDone);

    public int FocusMinutes => Buckets.Sum(b => b.FocusMinutes);

    public int StudyMinutes => Buckets.Sum(b => b.StudyMinutes);

    public int ProgrammingMinutes => Buckets.Sum(b => b.ProgrammingMinutes);

    public int HabitsDone => Buckets.Sum(b => b.HabitsDone);

    public int HabitsPlanned => Buckets.Sum(b => b.HabitsPlanned);

    public int Workouts => Buckets.Sum(b => b.Workouts);
}

/// <summary>
/// Расчёты аналитики. Каждый показатель считается из одного источника:
/// фокус — сессии таймера, учёба и программирование — дневник занятий (они не суммируются между собой),
/// задачи — по дате завершения, привычки — по расписанию, сон — только по дням с записью.
/// </summary>
public static class LifeAnalytics
{
    public static AnalyticsReport Build(AnalyticsInput input)
    {
        ArgumentNullException.ThrowIfNull(input);

        var from = Goal.StartOf(input.Period, input.Today);
        var to = input.Period switch
        {
            GoalPeriod.Day => from,
            GoalPeriod.Week => from.AddDays(6),
            GoalPeriod.Month => from.AddMonths(1).AddDays(-1),
            _ => from.AddYears(1).AddDays(-1),
        };

        var tasks = input.Tasks.Where(t => !t.IsDeleted).ToArray();
        var doneByDay = tasks
            .Where(t => t.CompletedAtUtc is not null)
            .GroupBy(t => LocalDate(t.CompletedAtUtc!.Value))
            .ToDictionary(g => g.Key, g => g.Count());

        var ended = input.Focus.Where(s => s.EndedAtUtc is not null).ToArray();
        var work = ended.Where(s => s.Category != FocusSession.BreakCategory).ToArray();
        var focusMinutes = new Dictionary<DateOnly, int>();
        foreach (var session in work)
        {
            var day = LocalDate(session.StartedAtUtc);
            focusMinutes[day] = focusMinutes.GetValueOrDefault(day) + (int)session.Elapsed(session.EndedAtUtc!.Value).TotalMinutes;
        }

        var buckets = Buckets(input.Period, from, to).Select(range => Bucket(input, range, doneByDay, focusMinutes)).ToArray();

        var inRange = work.Where(s => LocalDate(s.StartedAtUtc) >= from && LocalDate(s.StartedAtUtc) <= to).ToArray();
        var byCategory = inRange
            .GroupBy(s => s.Category ?? "Без категории")
            .ToDictionary(g => g.Key, g => g.Sum(s => (int)s.Elapsed(s.EndedAtUtc!.Value).TotalMinutes));
        var breaks = ended
            .Where(s => s.Category == FocusSession.BreakCategory && LocalDate(s.StartedAtUtc) >= from && LocalDate(s.StartedAtUtc) <= to)
            .Sum(s => (int)s.Elapsed(s.EndedAtUtc!.Value).TotalMinutes);

        var due = tasks.Where(t => t.Details.DueDate is { } d && d >= from && d <= to).ToArray();
        var goals = input.Goals.Where(g => g.PeriodEnd >= from && g.PeriodStart <= to).ToArray();
        var goalsDone = goals.Count(g => g.Progress(tasks) >= g.Target);

        var sleepDays = input.Sleep.Where(e => e.Date >= from && e.Date <= to && e.Date <= input.Today).ToArray();
        int? sleepAverage = sleepDays.Length == 0 ? null : (int)Math.Round(sleepDays.Average(e => e.Minutes));

        var load = DayLoad(input);
        var report = new AnalyticsReport(
            from, to, buckets, byCategory, breaks, due.Count(t => t.Status == PlanStatus.Done), due.Length,
            goalsDone, goals.Length, sleepAverage, sleepDays.Length, load, null, doneByDay);

        // Всё время по задаче, включая записанное до начала периода: иначе факт занижался бы.
        var spent = work.Where(s => s.TaskId is not null)
            .GroupBy(s => s.TaskId!.Value)
            .ToDictionary(g => g.Key, g => g.Sum(s => (int)s.Elapsed(s.EndedAtUtc!.Value).TotalMinutes));
        var compared = tasks
            .Where(t => t.CompletedAtUtc is { } at && LocalDate(at) >= from && LocalDate(at) <= to
                && t.Details.EstimateMinutes is not null && spent.ContainsKey(t.Id))
            .ToArray();
        report = report with
        {
            PlanFactTasks = compared.Length,
            PlannedTaskMinutes = compared.Sum(t => t.Details.EstimateMinutes!.Value),
            ActualTaskMinutes = compared.Sum(t => spent[t.Id]),
        };

        return report with { Index = input.Settings.ShowIndex ? Index(input, report) : null };
    }

    /// <summary>
    /// Индекс 0–100: взвешенное среднее только по тем частям, для которых есть данные.
    /// Задачи — доля выполненных из имеющих срок в периоде; фокус — минуты к ориентиру на прошедшие дни;
    /// привычки — выполненные к запланированным. Это личный ориентир, а не оценка человека.
    /// </summary>
    public static int? Index(AnalyticsInput input, AnalyticsReport report)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(report);

        var settings = input.Settings;
        var elapsedDays = Math.Max(1, (Min(report.To, input.Today).DayNumber - report.From.DayNumber) + 1);
        var parts = new List<(int Weight, double Value)>();

        if (report.TasksDueTotal > 0)
        {
            parts.Add((settings.TaskWeight, (double)report.TasksDueDone / report.TasksDueTotal));
        }

        if (report.FocusMinutes > 0)
        {
            parts.Add((settings.FocusWeight, Math.Min(1.0, (double)report.FocusMinutes / (settings.FocusGoalMinutesPerDay * elapsedDays))));
        }

        var excluded = settings.ExcludedHabitIds.ToHashSet();
        var habits = HabitRange(input.Habits.Where(h => !excluded.Contains(h.Id)), report.From, report.To, input.Today);
        if (habits.Planned > 0)
        {
            parts.Add((settings.HabitWeight, (double)habits.Done / habits.Planned));
        }

        var weight = parts.Sum(p => p.Weight);
        return weight == 0 ? null : (int)Math.Round(parts.Sum(p => p.Weight * p.Value) / weight * 100);
    }

    private static BucketStats Bucket(
        AnalyticsInput input,
        (string Label, DateOnly From, DateOnly To) range,
        Dictionary<DateOnly, int> doneByDay,
        Dictionary<DateOnly, int> focusMinutes)
    {
        bool In(DateOnly d) => d >= range.From && d <= range.To;

        var done = doneByDay.Where(p => In(p.Key)).Sum(p => p.Value);
        var focus = focusMinutes.Where(p => In(p.Key)).Sum(p => p.Value);
        var study = input.Study.Where(s => In(s.Date) && !s.IsProgramming).Sum(s => s.Minutes);
        var programming = input.Study.Where(s => In(s.Date) && s.IsProgramming).Sum(s => s.Minutes);
        var habits = HabitRange(input.Habits, range.From, range.To, input.Today);
        var sleep = input.Sleep.Where(e => In(e.Date) && e.Date <= input.Today).ToArray();
        int? sleepAverage = sleep.Length == 0 ? null : (int)Math.Round(sleep.Average(e => e.Minutes));
        var workouts = input.Workouts.Count(w => In(w.Date));

        return new BucketStats(range.Label, range.From, range.To, done, focus, study, programming, habits.Done, habits.Planned, sleepAverage, workouts);
    }

    private static List<(string Label, DateOnly From, DateOnly To)> Buckets(GoalPeriod period, DateOnly from, DateOnly to)
    {
        var result = new List<(string, DateOnly, DateOnly)>();
        switch (period)
        {
            case GoalPeriod.Day:
                result.Add(("День", from, to));
                break;
            case GoalPeriod.Year:
                for (var month = 0; month < 12; month++)
                {
                    var start = from.AddMonths(month);
                    result.Add((start.ToString("MMM", System.Globalization.CultureInfo.GetCultureInfo("ru-RU")), start, start.AddMonths(1).AddDays(-1)));
                }

                break;
            default:
                for (var day = from; day <= to; day = day.AddDays(1))
                {
                    result.Add((period == GoalPeriod.Week ? day.ToString("ddd", System.Globalization.CultureInfo.GetCultureInfo("ru-RU")) : day.Day.ToString(System.Globalization.CultureInfo.InvariantCulture), day, day));
                }

                break;
        }

        return result;
    }

    /// <summary>Нагрузка сегодняшнего дня: события календаря плюс оценки задач со сроком сегодня, минуты.</summary>
    private static int DayLoad(AnalyticsInput input)
    {
        var events = Schedule.Occurrences(input.Events, input.Today, input.Today).Sum(o => (int)(o.End - o.Start).TotalMinutes);
        var estimates = input.Tasks
            .Where(t => !t.IsDeleted && t.Status != PlanStatus.Done && t.Details.DueDate == input.Today)
            .Sum(t => t.Details.EstimateMinutes ?? 0);
        return events + estimates;
    }

    private static HabitWeek HabitRange(IEnumerable<Habit> habits, DateOnly from, DateOnly to, DateOnly today)
    {
        var done = 0;
        var planned = 0;
        foreach (var habit in habits)
        {
            for (var date = from; date <= to && date <= today; date = date.AddDays(1))
            {
                if (!habit.IsScheduled(date))
                {
                    continue;
                }

                planned++;
                done += habit.IsSuccess(date) ? 1 : 0;
            }
        }

        return new HabitWeek(done, planned);
    }

    private static DateOnly Min(DateOnly a, DateOnly b) => a < b ? a : b;

    private static DateOnly LocalDate(DateTimeOffset utc) =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(utc, AppTimeZone.Zone).DateTime);
}
