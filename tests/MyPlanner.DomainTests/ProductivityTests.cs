using MyPlanner.Domain.Goals;
using MyPlanner.Domain.Habits;
using MyPlanner.Domain.Notes;
using MyPlanner.Domain.Personal;
using MyPlanner.Domain.Planning;
using MyPlanner.Domain.Scheduling;
using MyPlanner.Domain.Sleep;
using Xunit;

namespace MyPlanner.DomainTests;

public sealed class ProductivityTests
{
    // Пятница.
    private static readonly DateOnly Today = new(2026, 12, 11);
    private static readonly DateTimeOffset Now = new(2026, 12, 11, 6, 0, 0, TimeSpan.Zero);

    private static CalendarEvent Event(string title, DateTime start, DateTime end) =>
        new() { Id = Guid.NewGuid(), Title = title, Start = start, End = end };

    [Fact]
    public void Overlapping_events_conflict_but_adjacent_ones_do_not()
    {
        var day = new DateTime(2026, 12, 11, 0, 0, 0);
        var occurrences = Schedule.Occurrences(
            [
                Event("A", day.AddHours(9), day.AddHours(11)),
                Event("B", day.AddHours(10), day.AddHours(12)),
                Event("C", day.AddHours(12), day.AddHours(13)),
            ],
            Today,
            Today);

        var conflict = Assert.Single(Schedule.Conflicts(occurrences));

        Assert.Equal(("A", "B"), (conflict.First.Title, conflict.Second.Title));
    }

    [Fact]
    public void Event_crossing_midnight_is_visible_on_both_days()
    {
        var night = Event("Дежурство", new(2026, 12, 11, 23, 0, 0), new(2026, 12, 12, 2, 0, 0));

        Assert.Single(Schedule.Occurrences([night], Today, Today));
        Assert.Single(Schedule.Occurrences([night], Today.AddDays(1), Today.AddDays(1)));
        Assert.Empty(Schedule.Occurrences([night], Today.AddDays(2), Today.AddDays(2)));
    }

    [Fact]
    public void Monthly_event_on_the_31st_does_not_drift()
    {
        var monthly = Event("Отчёт", new(2027, 1, 31, 9, 0, 0), new(2027, 1, 31, 10, 0, 0)) with
        {
            Repeat = RecurrenceFrequency.Monthly,
        };

        var days = Schedule.Occurrences([monthly], new(2027, 1, 1), new(2027, 3, 31)).Select(o => o.Start.Day);

        Assert.Equal([31, 28, 31], days);
    }

    [Fact]
    public void Free_slots_are_the_gaps_between_events()
    {
        var day = new DateTime(2026, 12, 11, 0, 0, 0);
        var occurrences = Schedule.Occurrences(
            [Event("A", day.AddHours(10), day.AddHours(12)), Event("B", day.AddHours(11), day.AddHours(11.5))],
            Today,
            Today);

        var slots = Schedule.FreeSlots(occurrences, Today, new(9, 0), new(18, 0));

        Assert.Equal([60, 360], slots.Select(s => s.Minutes));
    }

    [Fact]
    public void Day_template_applied_twice_gives_the_same_identifiers()
    {
        var template = DayTemplate.BuiltIn[0];

        Assert.Equal(template.ApplyTo(Today).Select(e => e.Id), template.ApplyTo(Today).Select(e => e.Id));
    }

    [Fact]
    public void Ics_export_can_be_imported_back()
    {
        var original = Event("Лекция; зал 1, корпус\\2", new(2026, 12, 14, 9, 0, 0), new(2026, 12, 14, 10, 30, 0)) with
        {
            Repeat = RecurrenceFrequency.Weekly,
            RepeatInterval = 2,
        };

        var imported = IcsFormat.Import(IcsFormat.Export([original], Now));

        Assert.True(imported.IsSuccess);
        Assert.Equal(original, Assert.Single(imported.Value.Events));
    }

    [Theory]
    [InlineData("")]
    [InlineData("привет")]
    [InlineData("BEGIN:VCALENDAR\r\nEND:VCALENDAR")]
    public void Ics_import_rejects_invalid_content(string content) =>
        Assert.True(IcsFormat.Import(content).IsFailure);

    [Fact]
    public void Ics_import_converts_utc_and_skips_unsupported_rules()
    {
        const string content = """
            BEGIN:VCALENDAR
            BEGIN:VEVENT
            SUMMARY:Звонок
            DTSTART:20261214T040000Z
            DTEND:20261214T050000Z
            END:VEVENT
            BEGIN:VEVENT
            SUMMARY:Сложный повтор
            DTSTART:20261214T040000Z
            RRULE:FREQ=WEEKLY;BYDAY=MO,WE
            END:VEVENT
            END:VCALENDAR
            """;

        var result = IcsFormat.Import(content);

        Assert.Equal(new DateTime(2026, 12, 14, 9, 0, 0), Assert.Single(result.Value.Events).Start);
        Assert.Equal(1, result.Value.Skipped);
    }

    [Fact]
    public void Week_goal_starts_on_monday()
    {
        var goal = Goal.Create("Спорт", GoalPeriod.Week, Today, 3, null).Value;

        Assert.Equal(new DateOnly(2026, 12, 7), goal.PeriodStart);
        Assert.Equal(new DateOnly(2026, 12, 13), goal.PeriodEnd);
    }

    [Fact]
    public void Project_goal_counts_completed_tasks_without_double_counting()
    {
        var goal = Goal.Create("Релиз", GoalPeriod.Week, Today, 3, "App").Value;
        var task = PlanTask.Create(new TaskDraft { Title = "Тест", Project = "app" }, Now).Value;
        var done = task.Complete(Today, Now).Value.Completed;

        Assert.Equal(1, goal.Progress([done]));
        Assert.Equal(1, goal.Progress([done]));
        Assert.Equal(0, goal.Progress([task]));
    }

    [Fact]
    public void Goal_carry_over_moves_the_remainder_once()
    {
        var goal = Goal.Create("Страницы", GoalPeriod.Week, Today.AddDays(-7), 100, null).Value.AddProgress(40);

        var first = goal.CarryOver(Today, 40).Value;
        var again = goal.CarryOver(Today, 40).Value;

        Assert.Equal(60, first.Next.Target);
        Assert.Equal(first.Next.Id, again.Next.Id);
        Assert.True(first.Source.CarryOver(Today, 40).IsFailure);
    }

    [Fact]
    public void Habit_pause_does_not_break_the_streak()
    {
        var habit = Habit.Create("Чтение", false, [], Today.AddDays(-5)).Value;
        habit = habit.Toggle(Today.AddDays(-5), Today).Value;
        habit = habit.Toggle(Today.AddDays(-4), Today).Value;
        habit = habit.Pause(Today.AddDays(-3), "Поездка").Value;
        habit = habit.Resume(Today.AddDays(-1)).Value;
        habit = habit.Toggle(Today.AddDays(-1), Today).Value;

        Assert.Equal(3, habit.Streak(Today));
    }

    [Fact]
    public void Missed_day_resets_the_streak_but_keeps_the_history()
    {
        var habit = Habit.Create("Чтение", false, [], Today.AddDays(-3)).Value;
        habit = habit.Toggle(Today.AddDays(-3), Today).Value;
        habit = habit.Toggle(Today, Today).Value;

        Assert.Equal(1, habit.Streak(Today));
        Assert.Equal(2, habit.Marks.Count);
    }

    [Fact]
    public void Avoid_habit_counts_clean_days_since_the_last_slip()
    {
        var habit = Habit.Create("Без сахара", true, [], Today.AddDays(-6)).Value;
        habit = habit.Toggle(Today.AddDays(-3), Today).Value;

        Assert.Equal(3, habit.Streak(Today));
    }

    [Fact]
    public void Habit_cannot_be_marked_in_the_future() =>
        Assert.True(Habit.Create("Чтение", false, [], Today).Value.Toggle(Today.AddDays(1), Today).IsFailure);

    [Fact]
    public void Sleep_over_midnight_has_the_right_duration()
    {
        var entry = SleepEntry.Create(Today, new(23, 30), new(7, 0)).Value;

        Assert.Equal(450, entry.Minutes);
        Assert.Equal(30, SleepStats.WeeklyDebtMinutes([entry], Today, 480));
    }

    [Theory]
    [InlineData(23, 45, true)]
    [InlineData(0, 20, false)]
    [InlineData(22, 0, false)]
    public void Wind_down_reminder_works_when_bedtime_is_after_midnight(int hour, int minute, bool expected) =>
        Assert.Equal(expected, SleepStats.IsWindDownTime(new(hour, minute), new(0, 15), 30));

    [Fact]
    public void Day_plan_holds_at_most_three_top_tasks()
    {
        var plan = DayPlan.For(Today);
        for (var i = 0; i < DayPlan.MaxTopTasks; i++)
        {
            plan = plan.ToggleTop(Guid.NewGuid()).Value;
        }

        Assert.True(plan.ToggleTop(Guid.NewGuid()).IsFailure);
    }

    [Fact]
    public void Journal_rejects_values_outside_the_scale() =>
        Assert.True((JournalEntry.For(Today) with { Mood = 6 }).Validate().IsFailure);

    [Fact]
    public void Note_converts_to_a_task_using_its_first_line()
    {
        var note = Note.Create("Купить билеты\nдо пятницы", "Поездка", Now).Value;

        var draft = note.ToTaskDraft();

        Assert.Equal("Купить билеты", draft.Title);
        Assert.Equal("Поездка", draft.Category);
    }

    [Fact]
    public void Task_postponed_three_times_needs_rethinking()
    {
        var task = PlanTask.Create(new TaskDraft { Title = "Отчёт", DueDate = Today }, Now).Value;
        for (var i = 1; i <= TaskRules.PostponeLimit; i++)
        {
            Assert.False(TaskRules.NeedsRethink(task));
            task = task.Reschedule(Today.AddDays(i), Now).Value;
        }

        Assert.True(TaskRules.NeedsRethink(task));
    }

    [Fact]
    public void Reminder_before_midnight_task_falls_on_the_previous_day()
    {
        var task = PlanTask.Create(
            new TaskDraft { Title = "Поезд", DueDate = Today, DueTime = new(0, 10), ReminderMinutesBefore = 30 },
            Now).Value;

        Assert.Equal(new DateTime(2026, 12, 10, 23, 40, 0), TaskRules.ReminderAt(task));
    }
}
