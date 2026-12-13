using MyPlanner.Domain.Common;

namespace MyPlanner.Domain.Fitness;

/// <summary>Один подход или отрезок. Заполняются только поля, подходящие упражнению.</summary>
public sealed record WorkoutSet(Guid Id, Guid ExerciseId, int? Reps, decimal? WeightKg, int? Minutes, decimal? DistanceKm);

public sealed record Workout : IDocument
{
    public const int MaxTitleLength = 100;
    public const int MaxSets = 200;
    public const int MaxReps = 10_000;
    public const int MaxMinutes = 1440;
    public const decimal MaxWeightKg = 1000;
    public const decimal MaxDistanceKm = 1000;

    public required Guid Id { get; init; }

    public required DateOnly Date { get; init; }

    public required string Title { get; init; }

    public IReadOnlyList<WorkoutSet> Sets { get; init; } = [];

    /// <summary>Длительность уже записана в учёт времени, повторно записывать нельзя.</summary>
    public bool IsTimeLogged { get; init; }

    public static Result<Workout> Create(DateOnly date, string? title)
    {
        var trimmed = title?.Trim() ?? string.Empty;
        return trimmed.Length is 0 or > MaxTitleLength
            ? Fail("workout.title", $"Название тренировки: от 1 до {MaxTitleLength} символов.")
            : Result.Ok(new Workout { Id = Guid.NewGuid(), Date = date, Title = trimmed });
    }

    /// <summary>Повторное добавление подхода с тем же идентификатором ничего не меняет.</summary>
    public Result<Workout> AddSet(WorkoutSet set)
    {
        ArgumentNullException.ThrowIfNull(set);

        if (Sets.Any(s => s.Id == set.Id))
        {
            return Result.Ok(this);
        }

        if (Sets.Count >= MaxSets)
        {
            return Fail("workout.too_many_sets", $"В тренировке не больше {MaxSets} подходов.");
        }

        if (set.Reps is null && set.Minutes is null && set.DistanceKm is null)
        {
            return Fail("workout.empty_set", "Укажите повторения, время или расстояние.");
        }

        if (set.Reps is < 1 or > MaxReps
            || set.Minutes is < 1 or > MaxMinutes
            || set.WeightKg is < 0 or > MaxWeightKg
            || set.DistanceKm is <= 0 or > MaxDistanceKm)
        {
            return Fail("workout.set_range", "Проверьте значения: они вне допустимых пределов.");
        }

        return Result.Ok(this with { Sets = [.. Sets, set] });
    }

    public Workout RemoveSet(Guid setId) => this with { Sets = Sets.Where(s => s.Id != setId).ToArray() };

    private static Result<Workout> Fail(string code, string message) => Result.Fail<Workout>(new DomainError(code, message));
}

public sealed record PlanItem(Guid ExerciseId, int Sets, int? Reps, int? Minutes);

public sealed record WorkoutPlan : IDocument
{
    public const int MaxItems = 30;

    public required Guid Id { get; init; }

    public required string Name { get; init; }

    public IReadOnlyList<PlanItem> Items { get; init; } = [];

    public static Result<WorkoutPlan> Create(string? name)
    {
        var trimmed = name?.Trim() ?? string.Empty;
        return trimmed.Length is 0 or > Workout.MaxTitleLength
            ? Fail("plan.name", $"Название плана: от 1 до {Workout.MaxTitleLength} символов.")
            : Result.Ok(new WorkoutPlan { Id = Guid.NewGuid(), Name = trimmed });
    }

    public Result<WorkoutPlan> AddItem(PlanItem item)
    {
        ArgumentNullException.ThrowIfNull(item);

        if (Items.Count >= MaxItems)
        {
            return Fail("plan.too_many", $"В плане не больше {MaxItems} упражнений.");
        }

        return item.Sets is < 1 or > 20 || item.Reps is < 1 or > Workout.MaxReps || item.Minutes is < 1 or > Workout.MaxMinutes
            ? Fail("plan.range", "Подходы: 1–20; повторения и минуты — положительные числа.")
            : Result.Ok(this with { Items = [.. Items, item] });
    }

    private static Result<WorkoutPlan> Fail(string code, string message) =>
        Result.Fail<WorkoutPlan>(new DomainError(code, message));
}
