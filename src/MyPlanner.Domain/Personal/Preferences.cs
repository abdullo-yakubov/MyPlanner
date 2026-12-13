using MyPlanner.Domain.Common;

namespace MyPlanner.Domain.Personal;

/// <summary>Настройки продуктивности. Одна запись.</summary>
public sealed record Preferences : IDocument
{
    public static readonly Guid SingleId = StableId.From("preferences");

    public Guid Id { get; init; } = SingleId;

    public int WorkMinutes { get; init; } = 25;

    public int BreakMinutes { get; init; } = 5;

    public int SleepGoalMinutes { get; init; } = 480;

    public TimeOnly Bedtime { get; init; } = new(23, 0);

    public int WindDownMinutes { get; init; } = 30;

    public IReadOnlyList<string> HiddenCards { get; init; } = [];

    public Result<Preferences> Validate()
    {
        if (WorkMinutes is < 1 or > 480 || BreakMinutes is < 1 or > 120)
        {
            return Fail("preferences.pomodoro", "Работа: 1–480 минут, отдых: 1–120 минут.");
        }

        if (SleepGoalMinutes is < 60 or > 960 || WindDownMinutes is < 0 or > 240)
        {
            return Fail("preferences.sleep", "Цель сна: 1–16 часов, напоминание: до 240 минут.");
        }

        return Result.Ok(this);
    }

    private static Result<Preferences> Fail(string code, string message) =>
        Result.Fail<Preferences>(new DomainError(code, message));
}

/// <summary>План дня: до трёх главных задач.</summary>
public sealed record DayPlan : IDocument
{
    public const int MaxTopTasks = 3;

    public required Guid Id { get; init; }

    public required DateOnly Date { get; init; }

    public IReadOnlyList<Guid> TopTaskIds { get; init; } = [];

    public static DayPlan For(DateOnly date) => new() { Id = StableId.ForDate(date), Date = date };

    public Result<DayPlan> ToggleTop(Guid taskId)
    {
        if (TopTaskIds.Contains(taskId))
        {
            return Result.Ok(this with { TopTaskIds = TopTaskIds.Where(id => id != taskId).ToArray() });
        }

        return TopTaskIds.Count >= MaxTopTasks
            ? Result.Fail<DayPlan>(new DomainError("plan.too_many", "Главных задач не больше трёх."))
            : Result.Ok(this with { TopTaskIds = [.. TopTaskIds, taskId] });
    }
}
