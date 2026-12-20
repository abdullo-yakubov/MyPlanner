using MyPlanner.Domain.Planning;
using Xunit;

namespace MyPlanner.DomainTests.Planning;

public sealed class PlanTaskTests
{
    private static readonly DateTimeOffset Now = new(2026, 1, 31, 7, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly Today = new(2026, 1, 31);

    [Fact]
    public void Monthly_series_keeps_its_day_after_a_short_month()
    {
        var january = Create(Recurring(RecurrenceFrequency.Monthly, Today));

        var february = january.Complete(Today, Now).Value.Next!;
        var march = february.Complete(new DateOnly(2026, 2, 28), Now).Value.Next!;

        Assert.Equal(new DateOnly(2026, 2, 28), february.Details.DueDate);
        Assert.Equal(new DateOnly(2026, 3, 31), march.Details.DueDate);
    }

    [Fact]
    public void Reopened_task_does_not_spawn_a_second_copy()
    {
        var task = Create(Recurring(RecurrenceFrequency.Daily, Today));

        var completed = task.Complete(Today, Now).Value.Completed;
        var reopened = completed.MoveTo(PlanStatus.Todo, Now).Value;
        var again = reopened.Complete(Today, Now).Value;

        Assert.Null(again.Next);
    }

    [Fact]
    public void Completing_twice_is_rejected()
    {
        var completed = Create(new TaskDraft { Title = "Отчёт" }).Complete(Today, Now).Value.Completed;

        Assert.Equal("task.already_done", completed.Complete(Today, Now).Error.Code);
    }

    [Fact]
    public void Next_instance_gets_an_unchecked_copy_of_the_checklist()
    {
        var task = Create(Recurring(RecurrenceFrequency.Weekly, Today)).AddChecklistItem("Шаг", Now).Value;
        task = task.ToggleChecklistItem(task.Checklist[0].Id, Now).Value;

        var next = task.Complete(Today, Now).Value.Next!;

        var item = Assert.Single(next.Checklist);
        Assert.False(item.IsDone);
        Assert.NotEqual(task.Checklist[0].Id, item.Id);
    }

    [Fact]
    public void Reschedule_records_history_once()
    {
        var task = Create(new TaskDraft { Title = "Отчёт", DueDate = Today });

        var moved = task.Reschedule(Today.AddDays(1), Now).Value;
        var unchanged = moved.Reschedule(Today.AddDays(1), Now).Value;

        var carryOver = Assert.Single(unchanged.CarryOvers);
        Assert.Equal(Today, carryOver.From);
        Assert.Equal(Today.AddDays(1), carryOver.To);
    }

    [Theory]
    [InlineData("", "task.title.empty")]
    [InlineData("   ", "task.title.empty")]
    public void Empty_title_is_rejected(string title, string code)
    {
        Assert.Equal(code, PlanTask.Create(new TaskDraft { Title = title }, Now).Error.Code);
    }

    [Fact]
    public void Today_view_includes_overdue_but_not_future_or_trashed_tasks()
    {
        var overdue = Create(new TaskDraft { Title = "Вчера", DueDate = Today.AddDays(-1) });
        var current = Create(new TaskDraft { Title = "Сегодня", DueDate = Today });
        var future = Create(new TaskDraft { Title = "Завтра", DueDate = Today.AddDays(1) });
        var trashed = current.MoveToTrash(Now);

        var result = TaskViews.Apply([future, current, overdue, trashed], new TaskQuery(TaskView.Today), Today);

        Assert.Equal(["Вчера", "Сегодня"], result.Select(t => t.Details.Title));
        Assert.True(TaskViews.IsOverdue(overdue, Today));
        Assert.False(TaskViews.IsOverdue(current, Today));
    }

    [Fact]
    public void Search_ignores_case_in_russian_text()
    {
        var task = Create(new TaskDraft { Title = "Купить Молоко" });

        var result = TaskViews.Apply([task], new TaskQuery(TaskView.Inbox, Search: "молоко"), Today);

        Assert.Single(result);
    }

    [Theory]
    [InlineData(true, 0, EisenhowerQuadrant.DoFirst)]
    [InlineData(true, 5, EisenhowerQuadrant.Schedule)]
    [InlineData(false, 1, EisenhowerQuadrant.Delegate)]
    [InlineData(false, 5, EisenhowerQuadrant.Eliminate)]
    public void Eisenhower_quadrant_follows_importance_and_urgency(bool important, int daysLeft, EisenhowerQuadrant expected)
    {
        var task = Create(new TaskDraft { Title = "Задача", IsImportant = important, DueDate = Today.AddDays(daysLeft) });

        Assert.Equal(expected, TaskViews.Quadrant(task, Today));
    }

    [Fact]
    public void Day_progress_counts_done_today_and_open_due_tasks_only()
    {
        var doneToday = Create(new TaskDraft { Title = "Готово" }).Complete(Today, Now).Value.Completed;
        var doneYesterday = Create(new TaskDraft { Title = "Вчера" }).Complete(Today, Now.AddDays(-1)).Value.Completed;
        var overdue = Create(new TaskDraft { Title = "Долг", DueDate = Today.AddDays(-2) });
        var dueToday = Create(new TaskDraft { Title = "Сегодня", DueDate = Today });
        var later = Create(new TaskDraft { Title = "Потом", DueDate = Today.AddDays(1) });
        var undated = Create(new TaskDraft { Title = "Без срока" });

        var progress = TaskViews.Progress(
            [doneToday, doneYesterday, overdue, dueToday, later, undated], Today, utc => DateOnly.FromDateTime(utc.UtcDateTime));

        Assert.Equal(new DayProgress(1, 3), progress);
    }

    private static PlanTask Create(TaskDraft draft) => PlanTask.Create(draft, Now).Value;

    private static TaskDraft Recurring(RecurrenceFrequency frequency, DateOnly due) => new()
    {
        Title = "Повтор",
        DueDate = due,
        Recurrence = RecurrenceRule.Create(frequency, 1, fromCompletion: false).Value,
    };
}
