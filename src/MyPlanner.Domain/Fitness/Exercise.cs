using MyPlanner.Domain.Common;

namespace MyPlanner.Domain.Fitness;

public enum ExerciseKind
{
    Strength = 0,
    Cardio = 1,
    Stretch = 2,
}

public sealed record Exercise : IDocument
{
    public const int MaxNameLength = 80;

    public required Guid Id { get; init; }

    public required string Name { get; init; }

    public ExerciseKind Kind { get; init; }

    /// <summary>Встроенный каталог. Пользовательские упражнения добавляются отдельно.</summary>
    public static IReadOnlyList<Exercise> BuiltIn { get; } =
    [
        Preset("push-up", "Отжимания", ExerciseKind.Strength),
        Preset("pull-up", "Подтягивания", ExerciseKind.Strength),
        Preset("squat", "Приседания", ExerciseKind.Strength),
        Preset("lunge", "Выпады", ExerciseKind.Strength),
        Preset("bench-press", "Жим лёжа", ExerciseKind.Strength),
        Preset("deadlift", "Становая тяга", ExerciseKind.Strength),
        Preset("overhead-press", "Жим стоя", ExerciseKind.Strength),
        Preset("row", "Тяга в наклоне", ExerciseKind.Strength),
        Preset("crunch", "Скручивания", ExerciseKind.Strength),
        Preset("plank", "Планка", ExerciseKind.Strength),
        Preset("running", "Бег", ExerciseKind.Cardio),
        Preset("walking", "Ходьба", ExerciseKind.Cardio),
        Preset("cycling", "Велосипед", ExerciseKind.Cardio),
        Preset("swimming", "Плавание", ExerciseKind.Cardio),
        Preset("jump-rope", "Скакалка", ExerciseKind.Cardio),
        Preset("full-stretch", "Общая растяжка", ExerciseKind.Stretch),
        Preset("leg-stretch", "Растяжка ног", ExerciseKind.Stretch),
        Preset("back-stretch", "Растяжка спины", ExerciseKind.Stretch),
    ];

    public static Result<Exercise> Create(string? name, ExerciseKind kind)
    {
        var trimmed = name?.Trim() ?? string.Empty;
        if (trimmed.Length is 0 or > MaxNameLength)
        {
            return Result.Fail<Exercise>(new DomainError("exercise.name", $"Название: от 1 до {MaxNameLength} символов."));
        }

        return Enum.IsDefined(kind)
            ? Result.Ok(new Exercise { Id = Guid.NewGuid(), Name = trimmed, Kind = kind })
            : Result.Fail<Exercise>(new DomainError("exercise.kind", "Неизвестный вид упражнения."));
    }

    private static Exercise Preset(string key, string name, ExerciseKind kind) =>
        new() { Id = StableId.From("exercise:" + key), Name = name, Kind = kind };
}
