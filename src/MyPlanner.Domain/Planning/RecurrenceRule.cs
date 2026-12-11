using MyPlanner.Domain.Common;

namespace MyPlanner.Domain.Planning;

public enum RecurrenceFrequency
{
    Daily = 0,
    Weekly = 1,
    Monthly = 2,
    Yearly = 3,
}

/// <summary>
/// Правило повторения задачи. FromCompletion = true: следующий срок считается от даты выполнения,
/// иначе — от запланированной даты (без накопления сдвигов при выполнении заранее или с опозданием).
/// </summary>
public sealed record RecurrenceRule
{
    public const int MaxInterval = 365;

    private RecurrenceRule(RecurrenceFrequency frequency, int interval, bool fromCompletion)
    {
        Frequency = frequency;
        Interval = interval;
        FromCompletion = fromCompletion;
    }

    public RecurrenceFrequency Frequency { get; }

    public int Interval { get; }

    public bool FromCompletion { get; }

    public static Result<RecurrenceRule> Create(RecurrenceFrequency frequency, int interval, bool fromCompletion)
    {
        if (!Enum.IsDefined(frequency))
        {
            return Result.Fail<RecurrenceRule>(new DomainError("recurrence.frequency.invalid", "Неизвестная периодичность."));
        }

        if (interval is < 1 or > MaxInterval)
        {
            return Result.Fail<RecurrenceRule>(new DomainError(
                "recurrence.interval.range",
                $"Интервал повтора должен быть от 1 до {MaxInterval}."));
        }

        return Result.Ok(new RecurrenceRule(frequency, interval, fromCompletion));
    }

    /// <summary>
    /// Возвращает ближайший срок строго позже <paramref name="today"/>.
    /// Пропущенные периоды не создают дубликатов: просроченная задача переносится на первый будущий период.
    /// </summary>
    public DateOnly NextOccurrence(DateOnly scheduled, DateOnly completedOn, DateOnly today)
    {
        if (FromCompletion)
        {
            var next = Shift(completedOn, 1);
            while (next <= today)
            {
                next = Shift(next, 1);
            }

            return next;
        }

        var steps = 1;
        var candidate = Shift(scheduled, steps);
        while (candidate <= today)
        {
            steps++;
            candidate = Shift(scheduled, steps);
        }

        return candidate;
    }

    private DateOnly Shift(DateOnly anchor, int steps) => Frequency switch
    {
        RecurrenceFrequency.Daily => anchor.AddDays(Interval * steps),
        RecurrenceFrequency.Weekly => anchor.AddDays(7 * Interval * steps),
        RecurrenceFrequency.Monthly => anchor.AddMonths(Interval * steps),
        RecurrenceFrequency.Yearly => anchor.AddYears(Interval * steps),
        _ => throw new InvalidOperationException("Неизвестная периодичность."),
    };
}
