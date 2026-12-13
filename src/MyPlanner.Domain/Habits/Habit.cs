using MyPlanner.Domain.Common;

namespace MyPlanner.Domain.Habits;

/// <summary>Пауза на болезнь или поездку. To = null — пауза ещё идёт.</summary>
public sealed record HabitPause(DateOnly From, DateOnly? To, string? Reason);

/// <summary>
/// Привычка. Для обычной привычки отмеченные даты — дни выполнения.
/// Для привычки «не делать» — дни срыва: остальные запланированные дни считаются успешными.
/// Штрафов нет: пропуск только прерывает серию, накопленные отметки не уменьшаются.
/// </summary>
public sealed record Habit : IDocument
{
    public const int MaxTitleLength = 100;

    public required Guid Id { get; init; }

    public required string Title { get; init; }

    public bool IsAvoid { get; init; }

    /// <summary>Дни недели по расписанию. Пусто — каждый день.</summary>
    public IReadOnlyList<DayOfWeek> Days { get; init; } = [];

    public required DateOnly CreatedOn { get; init; }

    public IReadOnlyList<DateOnly> Marks { get; init; } = [];

    public IReadOnlyList<HabitPause> Pauses { get; init; } = [];

    public static Result<Habit> Create(string? title, bool isAvoid, IReadOnlyList<DayOfWeek> days, DateOnly today)
    {
        ArgumentNullException.ThrowIfNull(days);
        var trimmed = title?.Trim() ?? string.Empty;
        if (trimmed.Length is 0 or > MaxTitleLength)
        {
            return Fail("habit.title", $"Название привычки: от 1 до {MaxTitleLength} символов.");
        }

        return Result.Ok(new Habit
        {
            Id = Guid.NewGuid(),
            Title = trimmed,
            IsAvoid = isAvoid,
            Days = days.Distinct().ToArray(),
            CreatedOn = today,
        });
    }

    public bool IsPaused(DateOnly date) => Pauses.Any(p => date >= p.From && (p.To is null || date <= p.To));

    public bool IsScheduled(DateOnly date) =>
        date >= CreatedOn && (Days.Count == 0 || Days.Contains(date.DayOfWeek)) && !IsPaused(date);

    public bool IsMarked(DateOnly date) => Marks.Contains(date);

    public bool IsSuccess(DateOnly date) => IsAvoid ? !IsMarked(date) : IsMarked(date);

    public Result<Habit> Toggle(DateOnly date, DateOnly today)
    {
        if (date > today || date < CreatedOn)
        {
            return Fail("habit.date", "Отметить можно только прошедший день после создания привычки.");
        }

        return Result.Ok(this with
        {
            Marks = IsMarked(date) ? Marks.Where(d => d != date).ToArray() : [.. Marks, date],
        });
    }

    public Result<Habit> Pause(DateOnly today, string? reason) =>
        Pauses.Any(p => p.To is null)
            ? Fail("habit.already_paused", "Привычка уже на паузе.")
            : Result.Ok(this with { Pauses = [.. Pauses, new HabitPause(today, null, reason?.Trim())] });

    public Result<Habit> Resume(DateOnly today)
    {
        if (!Pauses.Any(p => p.To is null))
        {
            return Fail("habit.not_paused", "Привычка не на паузе.");
        }

        var yesterday = today.AddDays(-1);
        return Result.Ok(this with
        {
            // Пауза, снятая в день начала, не оставляет следа.
            Pauses = Pauses
                .Select(p => p.To is null ? p with { To = yesterday } : p)
                .Where(p => p.To >= p.From)
                .ToArray(),
        });
    }

    /// <summary>
    /// Число успешных запланированных дней подряд. Дни вне расписания и на паузе серию не прерывают.
    /// Ещё не отмеченный сегодняшний день тоже не прерывает.
    /// </summary>
    public int Streak(DateOnly today)
    {
        var streak = 0;
        for (var date = today; date >= CreatedOn; date = date.AddDays(-1))
        {
            if (!IsScheduled(date))
            {
                continue;
            }

            if (IsSuccess(date))
            {
                streak++;
            }
            else if (date != today)
            {
                break;
            }
        }

        return streak;
    }

    private static Result<Habit> Fail(string code, string message) => Result.Fail<Habit>(new DomainError(code, message));
}

public sealed record HabitWeek(int Done, int Planned);

public static class HabitStats
{
    /// <summary>Сколько запланированных отметок выполнено за неделю (до сегодняшнего дня включительно).</summary>
    public static HabitWeek Week(IEnumerable<Habit> habits, DateOnly weekStart, DateOnly today)
    {
        ArgumentNullException.ThrowIfNull(habits);

        var done = 0;
        var planned = 0;
        foreach (var habit in habits)
        {
            for (var offset = 0; offset < 7; offset++)
            {
                var date = weekStart.AddDays(offset);
                if (date > today || !habit.IsScheduled(date))
                {
                    continue;
                }

                planned++;
                done += habit.IsSuccess(date) ? 1 : 0;
            }
        }

        return new HabitWeek(done, planned);
    }

    /// <summary>Отметки обычных привычек по дням — для календаря активности.</summary>
    public static IReadOnlyDictionary<DateOnly, int> Activity(IEnumerable<Habit> habits) =>
        habits.Where(h => !h.IsAvoid)
            .SelectMany(h => h.Marks)
            .GroupBy(d => d)
            .ToDictionary(g => g.Key, g => g.Count());
}
