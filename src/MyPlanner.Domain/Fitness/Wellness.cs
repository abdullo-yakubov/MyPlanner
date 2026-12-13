using MyPlanner.Domain.Common;

namespace MyPlanner.Domain.Fitness;

/// <summary>Вес, введённый вручную. Одна запись на день.</summary>
public sealed record BodyWeight : IDocument
{
    public required Guid Id { get; init; }

    public required DateOnly Date { get; init; }

    public required decimal Kg { get; init; }

    public static Result<BodyWeight> Create(DateOnly date, decimal kg) =>
        kg is < 20 or > 400
            ? Result.Fail<BodyWeight>(new DomainError("weight.range", "Вес: от 20 до 400 кг."))
            : Result.Ok(new BodyWeight { Id = StableId.From(FormattableString.Invariant($"weight:{date.DayNumber}")), Date = date, Kg = kg });
}

/// <summary>Самооценка за день: вода, настроение и энергия. Незаполненное остаётся пустым.</summary>
public sealed record WellnessEntry : IDocument
{
    public const int MaxWaterMl = 10_000;

    public required Guid Id { get; init; }

    public required DateOnly Date { get; init; }

    public int WaterMl { get; init; }

    /// <summary>От 1 до 5.</summary>
    public int? Mood { get; init; }

    /// <summary>От 1 до 5.</summary>
    public int? Energy { get; init; }

    public static WellnessEntry For(DateOnly date) =>
        new() { Id = StableId.From(FormattableString.Invariant($"wellness:{date.DayNumber}")), Date = date };

    public WellnessEntry AddWater(int ml) => this with { WaterMl = Math.Clamp(WaterMl + ml, 0, MaxWaterMl) };

    public Result<WellnessEntry> Rate(int? mood, int? energy) =>
        mood is < 1 or > 5 || energy is < 1 or > 5
            ? Result.Fail<WellnessEntry>(new DomainError("wellness.range", "Оценка: от 1 до 5."))
            : Result.Ok(this with { Mood = mood, Energy = energy });
}

public sealed record FitnessSettings : IDocument
{
    public static readonly Guid SingleId = StableId.From("fitness-settings");

    public Guid Id { get; init; } = SingleId;

    public int WeeklyWorkoutGoal { get; init; } = 3;

    public int RestSeconds { get; init; } = 90;

    public bool TrackWater { get; init; }

    public int WaterGoalMl { get; init; } = 2000;

    /// <summary>Привычка, которая отмечается сама, когда в тренировку добавлен подход. Null — связи нет.</summary>
    public Guid? HabitId { get; init; }

    public Result<FitnessSettings> Validate() =>
        WeeklyWorkoutGoal is < 1 or > 14 || RestSeconds is < 10 or > 600 || WaterGoalMl is < 250 or > WellnessEntry.MaxWaterMl
            ? Result.Fail<FitnessSettings>(new DomainError("fitness.settings", "Тренировок: 1–14, отдых: 10–600 секунд, вода: 250–10000 мл."))
            : Result.Ok(this);
}

public sealed record PersonalRecord(Guid ExerciseId, decimal? MaxWeightKg, int? MaxReps, int? MaxMinutes, decimal? MaxDistanceKm);

public sealed record FitnessPeriod(int Workouts, int Sets, int CardioMinutes, decimal DistanceKm, decimal LiftedKg);

public static class FitnessStats
{
    /// <summary>Лучшие значения по каждому упражнению. Всегда считаются из истории и нигде не дублируются.</summary>
    public static IReadOnlyList<PersonalRecord> Records(IEnumerable<Workout> workouts)
    {
        ArgumentNullException.ThrowIfNull(workouts);

        return workouts.SelectMany(w => w.Sets)
            .GroupBy(s => s.ExerciseId)
            .Select(g => new PersonalRecord(
                g.Key,
                g.Max(s => s.WeightKg is > 0 ? s.WeightKg : null),
                g.Max(s => s.Reps),
                g.Max(s => s.Minutes),
                g.Max(s => s.DistanceKm)))
            .ToArray();
    }

    /// <summary>
    /// Итоги за период. Поднятый вес = сумма «вес × повторения» по подходам, где указаны оба значения.
    /// </summary>
    public static FitnessPeriod Period(IEnumerable<Workout> workouts, IEnumerable<Exercise> exercises, DateOnly from, DateOnly to)
    {
        ArgumentNullException.ThrowIfNull(workouts);
        ArgumentNullException.ThrowIfNull(exercises);

        var cardio = exercises.Where(e => e.Kind == ExerciseKind.Cardio).Select(e => e.Id).ToHashSet();
        var inRange = workouts.Where(w => w.Date >= from && w.Date <= to).ToArray();
        var sets = inRange.SelectMany(w => w.Sets).ToArray();
        return new FitnessPeriod(
            inRange.Length,
            sets.Length,
            sets.Where(s => cardio.Contains(s.ExerciseId)).Sum(s => s.Minutes ?? 0),
            sets.Sum(s => s.DistanceKm ?? 0),
            sets.Sum(s => (s.WeightKg ?? 0) * (s.Reps ?? 0)));
    }
}
