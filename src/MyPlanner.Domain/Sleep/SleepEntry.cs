using MyPlanner.Domain.Common;

namespace MyPlanner.Domain.Sleep;

/// <summary>Сон, введённый пользователем вручную. Это не медицинское измерение.</summary>
public sealed record SleepEntry : IDocument
{
    public required Guid Id { get; init; }

    /// <summary>Дата пробуждения.</summary>
    public required DateOnly Date { get; init; }

    public required TimeOnly Bedtime { get; init; }

    public required TimeOnly WakeTime { get; init; }

    /// <summary>Длительность с учётом перехода через полночь.</summary>
    public int Minutes => (int)(WakeTime - Bedtime).TotalMinutes;

    public static Result<SleepEntry> Create(DateOnly date, TimeOnly bedtime, TimeOnly wakeTime) =>
        bedtime == wakeTime
            ? Result.Fail<SleepEntry>(new DomainError("sleep.same_time", "Время сна и пробуждения совпадают."))
            : Result.Ok(new SleepEntry { Id = StableId.ForDate(date), Date = date, Bedtime = bedtime, WakeTime = wakeTime });
}

public sealed record SleepDay(DateOnly Date, int? Minutes);

public static class SleepStats
{
    /// <summary>Последние <paramref name="days"/> дней, включая дни без записи.</summary>
    public static IReadOnlyList<SleepDay> Series(IEnumerable<SleepEntry> entries, DateOnly today, int days)
    {
        var byDate = entries.ToDictionary(e => e.Date, e => e.Minutes);
        return Enumerable.Range(0, days)
            .Select(i => today.AddDays(i - days + 1))
            .Select(date => new SleepDay(date, byDate.TryGetValue(date, out var minutes) ? minutes : null))
            .ToArray();
    }

    /// <summary>
    /// Оценочный дефицит за неделю в минутах. Учитываются только дни с записями:
    /// отсутствие записи не означает отсутствие сна.
    /// </summary>
    public static int WeeklyDebtMinutes(IEnumerable<SleepEntry> entries, DateOnly today, int goalMinutes) =>
        Math.Max(0, Series(entries, today, 7).Where(d => d.Minutes is not null).Sum(d => goalMinutes - d.Minutes!.Value));

    /// <summary>Пора ли напомнить о подготовке ко сну. Корректно работает, если отбой после полуночи.</summary>
    public static bool IsWindDownTime(TimeOnly now, TimeOnly bedtime, int minutesBefore) =>
        minutesBefore > 0 && (bedtime - now).TotalMinutes is var left && left > 0 && left <= minutesBefore;
}
