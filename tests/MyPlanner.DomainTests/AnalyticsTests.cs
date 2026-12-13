using MyPlanner.Domain.Analytics;
using MyPlanner.Domain.Goals;
using MyPlanner.Domain.Habits;
using MyPlanner.Domain.Planning;
using MyPlanner.Domain.Study;
using Xunit;

namespace MyPlanner.DomainTests;

public sealed class AnalyticsTests
{
    // Пятница; неделя начинается в понедельник 7 декабря.
    private static readonly DateOnly Today = new(2026, 12, 11);

    [Fact]
    public void No_data_gives_no_index_and_no_sleep_average()
    {
        var report = LifeAnalytics.Build(Input(settings: new AnalyticsSettings { ShowIndex = true }));

        Assert.Equal(7, report.Buckets.Count);
        Assert.Null(report.Index);
        Assert.Null(report.SleepAverageMinutes);
        Assert.All(report.Buckets, b => Assert.Null(b.SleepAverageMinutes));
    }

    [Fact]
    public void Focus_is_counted_on_the_local_day_and_breaks_are_separate()
    {
        // 20:00 UTC 10 декабря — это уже 11 декабря в Душанбе.
        var work = Focus(new DateTimeOffset(2026, 12, 10, 20, 0, 0, TimeSpan.Zero), 50, "Учёба");
        var rest = Focus(new DateTimeOffset(2026, 12, 11, 5, 0, 0, TimeSpan.Zero), 15, FocusSession.BreakCategory);

        var report = LifeAnalytics.Build(Input(focus: [work, rest]));

        Assert.Equal(50, report.Buckets.Single(b => b.From == Today).FocusMinutes);
        Assert.Equal(50, report.FocusMinutes);
        Assert.Equal(15, report.BreakMinutes);
        Assert.Equal(50, report.FocusByCategory["Учёба"]);
    }

    [Fact]
    public void Plan_and_fact_compare_only_estimated_tasks_with_recorded_time()
    {
        var task = PlanTask.Create(new TaskDraft { Title = "Отчёт", EstimateMinutes = 30 }, new DateTimeOffset(2026, 12, 11, 4, 0, 0, TimeSpan.Zero)).Value
            with
        { CompletedAtUtc = new DateTimeOffset(2026, 12, 11, 8, 0, 0, TimeSpan.Zero) };
        var session = FocusSession.Manual(task.Id, null, 45, new DateTimeOffset(2026, 12, 11, 7, 0, 0, TimeSpan.Zero)).Value;

        var report = LifeAnalytics.Build(Input(tasks: [task], focus: [session]));

        Assert.Equal((1, 30, 45), (report.PlanFactTasks, report.PlannedTaskMinutes, report.ActualTaskMinutes));
    }

    [Fact]
    public void Study_and_programming_are_not_added_together()
    {
        var report = LifeAnalytics.Build(Input(study:
        [
            StudySession.Create(Today, "Алгебра", 40, false).Value,
            StudySession.Create(Today, "C#", 90, true).Value,
        ]));

        Assert.Equal((40, 90), (report.StudyMinutes, report.ProgrammingMinutes));
    }

    [Fact]
    public void Index_uses_only_parts_with_data()
    {
        var done = Task(Today) with
        {
            Status = PlanStatus.Done,
            CompletedAtUtc = new DateTimeOffset(2026, 12, 11, 6, 0, 0, TimeSpan.Zero),
        };
        // 300 минут из ориентира 120 × 5 прошедших дней.
        var focus = Focus(new DateTimeOffset(2026, 12, 9, 5, 0, 0, TimeSpan.Zero), 300, null);

        var report = LifeAnalytics.Build(Input(
            tasks: [done, Task(Today)],
            focus: [focus],
            settings: new AnalyticsSettings { ShowIndex = true }));

        Assert.Equal((1, 2), (report.TasksDueDone, report.TasksDueTotal));
        Assert.Equal(50, report.Index);
        Assert.Null(LifeAnalytics.Build(Input(tasks: [done])).Index);
    }

    [Fact]
    public void Excluded_habits_do_not_affect_the_index()
    {
        var habit = Habit.Create("Личное", false, [DayOfWeek.Friday], Today).Value.Toggle(Today, Today).Value;

        var included = LifeAnalytics.Build(Input(habits: [habit], settings: new AnalyticsSettings { ShowIndex = true }));
        var excluded = LifeAnalytics.Build(Input(
            habits: [habit],
            settings: new AnalyticsSettings { ShowIndex = true, ExcludedHabitIds = [habit.Id] }));

        Assert.Equal(100, included.Index);
        Assert.Null(excluded.Index);
        Assert.Equal(1, excluded.HabitsDone);
    }

    [Theory]
    [InlineData(GoalPeriod.Day, 1)]
    [InlineData(GoalPeriod.Week, 7)]
    [InlineData(GoalPeriod.Month, 31)]
    [InlineData(GoalPeriod.Year, 12)]
    public void Each_period_has_its_own_buckets(GoalPeriod period, int expected) =>
        Assert.Equal(expected, LifeAnalytics.Build(Input(period: period)).Buckets.Count);

    [Fact]
    public void Settings_reject_zero_weights()
    {
        var settings = new AnalyticsSettings { TaskWeight = 0, FocusWeight = 0, HabitWeight = 0 };

        Assert.True(settings.Validate().IsFailure);
    }

    private static PlanTask Task(DateOnly due) =>
        PlanTask.Create(new TaskDraft { Title = "Задача", DueDate = due }, DateTimeOffset.UnixEpoch).Value;

    private static FocusSession Focus(DateTimeOffset startedAtUtc, int minutes, string? category) =>
        FocusSession.Manual(null, category, minutes, startedAtUtc.AddMinutes(minutes)).Value;

    private static AnalyticsInput Input(
        GoalPeriod period = GoalPeriod.Week,
        IReadOnlyList<PlanTask>? tasks = null,
        IReadOnlyList<FocusSession>? focus = null,
        IReadOnlyList<StudySession>? study = null,
        IReadOnlyList<Habit>? habits = null,
        AnalyticsSettings? settings = null) =>
        new(Today, period, tasks ?? [], focus ?? [], study ?? [], habits ?? [], [], [], [], [], settings ?? new AnalyticsSettings());
}
