using MyPlanner.Domain.Common;
using MyPlanner.Domain.Planning;
using MyPlanner.Domain.Time;

namespace MyPlanner.Domain.Goals;

public enum GoalPeriod
{
    Day = 0,
    Week = 1,
    Month = 2,
    Year = 3,
}

public sealed record GoalCarry(Goal Source, Goal Next);

/// <summary>
/// Измеримая цель на период. Если указан проект, прогресс — число выполненных за период задач проекта,
/// иначе пользователь отмечает прогресс сам. Прогресс по задачам всегда считается заново.
/// </summary>
public sealed record Goal : IDocument
{
    public const int MaxTitleLength = 200;
    public const int MaxTarget = 100_000;

    public required Guid Id { get; init; }

    public required string Title { get; init; }

    public GoalPeriod Period { get; init; }

    public required DateOnly PeriodStart { get; init; }

    public required int Target { get; init; }

    public int ManualProgress { get; init; }

    public string? Project { get; init; }

    /// <summary>Незавершённый остаток уже перенесён в следующий период.</summary>
    public bool IsCarried { get; init; }

    public DateOnly PeriodEnd => Period switch
    {
        GoalPeriod.Day => PeriodStart,
        GoalPeriod.Week => PeriodStart.AddDays(6),
        GoalPeriod.Month => PeriodStart.AddMonths(1).AddDays(-1),
        _ => PeriodStart.AddYears(1).AddDays(-1),
    };

    /// <summary>Начало периода, в который попадает дата. Неделя начинается в понедельник.</summary>
    public static DateOnly StartOf(GoalPeriod period, DateOnly date) => period switch
    {
        GoalPeriod.Day => date,
        GoalPeriod.Week => date.AddDays(-(((int)date.DayOfWeek + 6) % 7)),
        GoalPeriod.Month => new DateOnly(date.Year, date.Month, 1),
        _ => new DateOnly(date.Year, 1, 1),
    };

    public static Result<Goal> Create(string? title, GoalPeriod period, DateOnly date, int target, string? project)
    {
        var trimmed = title?.Trim() ?? string.Empty;
        if (trimmed.Length is 0 or > MaxTitleLength)
        {
            return Fail("goal.title", $"Название цели: от 1 до {MaxTitleLength} символов.");
        }

        if (target is < 1 or > MaxTarget)
        {
            return Fail("goal.target", $"Целевое значение: от 1 до {MaxTarget}.");
        }

        if (!Enum.IsDefined(period))
        {
            return Fail("goal.period", "Неизвестный период.");
        }

        return Result.Ok(new Goal
        {
            Id = Guid.NewGuid(),
            Title = trimmed,
            Period = period,
            PeriodStart = StartOf(period, date),
            Target = target,
            Project = string.IsNullOrWhiteSpace(project) ? null : project.Trim(),
        });
    }

    public int Progress(IEnumerable<PlanTask> tasks)
    {
        ArgumentNullException.ThrowIfNull(tasks);
        if (Project is null)
        {
            return ManualProgress;
        }

        return tasks.Count(task =>
            !task.IsDeleted
            && task.CompletedAtUtc is { } completed
            && string.Equals(task.Details.Project, Project, StringComparison.OrdinalIgnoreCase)
            && LocalDate(completed) is var day
            && day >= PeriodStart
            && day <= PeriodEnd);
    }

    public Goal AddProgress(int delta) => this with { ManualProgress = Math.Clamp(ManualProgress + delta, 0, MaxTarget) };

    /// <summary>
    /// Переносит невыполненный остаток в текущий период. Идентификатор новой цели зависит только от исходной,
    /// поэтому повторный перенос не создаёт дубликат.
    /// </summary>
    public Result<GoalCarry> CarryOver(DateOnly today, int progress)
    {
        if (PeriodEnd >= today)
        {
            return Result.Fail<GoalCarry>(new DomainError("goal.period_active", "Период цели ещё не закончился."));
        }

        if (IsCarried || progress >= Target)
        {
            return Result.Fail<GoalCarry>(new DomainError("goal.nothing_to_carry", "Переносить нечего."));
        }

        var next = this with
        {
            Id = StableId.From($"carry:{Id:N}"),
            PeriodStart = StartOf(Period, today),
            Target = Target - progress,
            ManualProgress = 0,
        };
        return Result.Ok(new GoalCarry(this with { IsCarried = true }, next));
    }

    private static DateOnly LocalDate(DateTimeOffset utc) =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(utc, AppTimeZone.Zone).DateTime);

    private static Result<Goal> Fail(string code, string message) => Result.Fail<Goal>(new DomainError(code, message));
}
