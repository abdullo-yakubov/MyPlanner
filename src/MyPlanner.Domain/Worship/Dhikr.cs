using MyPlanner.Domain.Common;

namespace MyPlanner.Domain.Worship;

/// <summary>Счётчик зикра с дневной историей. Состояние сохраняется после каждого нажатия.</summary>
public sealed record DhikrCounter : IDocument
{
    public const int MaxTitleLength = 100;
    public const int MaxGoal = 100_000;

    public required Guid Id { get; init; }

    public required string Title { get; init; }

    public required int Goal { get; init; }

    public IReadOnlyDictionary<DateOnly, int> History { get; init; } = new Dictionary<DateOnly, int>();

    public static IReadOnlyList<DhikrCounter> Standard { get; } =
    [
        BuiltIn("subhanallah", "СубханАллах", 33),
        BuiltIn("alhamdulillah", "Альхамдулиллях", 33),
        BuiltIn("allahu-akbar", "Аллаху акбар", 34),
        BuiltIn("astaghfirullah", "Астагфируллах", 100),
    ];

    public int CountOn(DateOnly date) => History.GetValueOrDefault(date);

    public static Result<DhikrCounter> Create(string? title, int goal)
    {
        var trimmed = title?.Trim() ?? string.Empty;
        if (trimmed.Length is 0 or > MaxTitleLength)
        {
            return Fail("dhikr.title", $"Название: от 1 до {MaxTitleLength} символов.");
        }

        if (goal is < 1 or > MaxGoal)
        {
            return Fail("dhikr.goal", $"Цель: от 1 до {MaxGoal}.");
        }

        return Result.Ok(new DhikrCounter { Id = Guid.NewGuid(), Title = trimmed, Goal = goal });
    }

    public Result<DhikrCounter> WithGoal(int goal) =>
        goal is < 1 or > MaxGoal ? Fail("dhikr.goal", $"Цель: от 1 до {MaxGoal}.") : Result.Ok(this with { Goal = goal });

    public DhikrCounter Tap(DateOnly date) => Set(date, CountOn(date) + 1);

    /// <summary>Отменяет случайное нажатие.</summary>
    public DhikrCounter Undo(DateOnly date) => Set(date, CountOn(date) - 1);

    public DhikrCounter Reset(DateOnly date) => Set(date, 0);

    private DhikrCounter Set(DateOnly date, int count)
    {
        var history = History.ToDictionary(p => p.Key, p => p.Value);
        if (count > 0)
        {
            history[date] = count;
        }
        else
        {
            history.Remove(date);
        }

        return this with { History = history };
    }

    private static DhikrCounter BuiltIn(string key, string title, int goal) =>
        new() { Id = StableId.From($"dhikr:{key}"), Title = title, Goal = goal };

    private static Result<DhikrCounter> Fail(string code, string message) =>
        Result.Fail<DhikrCounter>(new DomainError(code, message));
}
