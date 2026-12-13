using MyPlanner.Domain.Planning;
using MyPlanner.Domain.Scheduling;
using MyPlanner.Domain.SmartPlanning;
using Xunit;

namespace MyPlanner.DomainTests;

public sealed class SmartPlannerTests
{
    private static readonly DateOnly Today = new(2026, 12, 11);

    [Fact]
    public void Due_today_and_overdue_come_before_high_priority_tasks_due_later()
    {
        var later = Task("Через год", PlanPriority.High, Today.AddYears(1));
        var today = Task("Сегодня", PlanPriority.Low, Today);
        var overdue = Task("Просрочена", PlanPriority.Low, Today.AddDays(-3));

        var proposal = Propose([later, today, overdue]);

        Assert.Equal(["Просрочена", "Сегодня", "Через год"], proposal.Blocks.Select(b => b.Title));
    }

    [Fact]
    public void A_distant_due_date_does_not_outrank_an_undated_high_priority_task()
    {
        var distant = Task("Далёкий срок", PlanPriority.Low, Today.AddYears(1));
        var urgent = Task("Без даты", PlanPriority.High);

        var proposal = Propose([distant, urgent]);

        Assert.Equal(["Без даты", "Далёкий срок"], proposal.Blocks.Select(b => b.Title));
    }

    [Fact]
    public void Blocks_avoid_busy_time_rest_bedtime_and_the_past()
    {
        var busy = new Occurrence(Guid.NewGuid(), "Пара", At(10, 0), At(12, 0));
        var tasks = Enumerable.Range(1, 8).Select(i => Task($"Задача {i}", estimate: 60)).ToArray();

        var proposal = Propose(tasks, busy: [busy], notBefore: At(9, 0), bedtime: new(19, 0), windDown: 30);

        Assert.NotEmpty(proposal.Blocks);
        Assert.All(proposal.Blocks, block =>
        {
            Assert.True(block.Start >= At(9, 0));
            Assert.True(block.End <= At(18, 30));
            Assert.False(block.Start < busy.End && block.End > busy.Start);
            Assert.False(block.Start < At(14, 0) && block.End > At(13, 0));
        });
    }

    [Fact]
    public void Done_and_already_planned_tasks_are_skipped()
    {
        var done = Task("Готово") with { Status = PlanStatus.Done };
        var planned = Task("Уже в календаре");

        var proposal = Propose([done, planned], alreadyPlanned: [planned.Id]);

        Assert.Empty(proposal.Blocks);
    }

    [Fact]
    public void Overload_is_reported_and_urgent_leftovers_are_listed()
    {
        var tasks = Enumerable.Range(1, 3).Select(i => Task($"Большая {i}", due: Today, estimate: 480)).ToArray();

        var proposal = Propose(tasks);

        Assert.Single(proposal.Blocks);
        Assert.Equal(2, proposal.Unplaced.Count);
        Assert.Contains(proposal.Warnings, w => w.StartsWith("Перегрузка", StringComparison.Ordinal));
    }

    [Fact]
    public void Number_of_blocks_is_limited_and_default_estimate_is_flagged()
    {
        var tasks = Enumerable.Range(1, 30).Select(i => Task($"Мелкая {i}")).ToArray();

        var proposal = Propose(tasks);

        Assert.Equal(SmartPlanner.MaxBlocks, proposal.Blocks.Count);
        Assert.All(proposal.Blocks, b => Assert.True(b.UsedDefaultEstimate));
    }

    private static DateTime At(int hour, int minute) => Today.ToDateTime(new TimeOnly(hour, minute));

    private static PlanTask Task(string title, PlanPriority priority = PlanPriority.None, DateOnly? due = null, int? estimate = null) =>
        PlanTask.Create(
            new TaskDraft { Title = title, Priority = priority, DueDate = due, EstimateMinutes = estimate },
            DateTimeOffset.UnixEpoch).Value;

    private static PlanProposal Propose(
        IReadOnlyList<PlanTask> tasks,
        IReadOnlyList<Occurrence>? busy = null,
        DateTime? notBefore = null,
        TimeOnly? bedtime = null,
        int windDown = 0,
        IReadOnlyList<Guid>? alreadyPlanned = null) =>
        SmartPlanner.Propose(new PlannerInput(
            Today,
            notBefore ?? At(0, 0),
            tasks,
            busy ?? [],
            (alreadyPlanned ?? []).ToHashSet(),
            bedtime ?? new TimeOnly(0, 0),
            windDown,
            new PlannerSettings()));
}
