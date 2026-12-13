using MyPlanner.Domain.Planning;

namespace MyPlanner.Domain.Scheduling;

public sealed record Occurrence(Guid EventId, string Title, DateTime Start, DateTime End);

public sealed record Conflict(Occurrence First, Occurrence Second);

public sealed record TimeSlot(DateTime Start, DateTime End)
{
    public int Minutes => (int)(End - Start).TotalMinutes;
}

/// <summary>Расчёты по календарю: повторы, пересечения и свободные окна.</summary>
public static class Schedule
{
    /// <summary>Все вхождения событий, пересекающие даты от <paramref name="from"/> до <paramref name="to"/> включительно.</summary>
    public static IReadOnlyList<Occurrence> Occurrences(IEnumerable<CalendarEvent> events, DateOnly from, DateOnly to)
    {
        ArgumentNullException.ThrowIfNull(events);

        var windowStart = from.ToDateTime(TimeOnly.MinValue);
        var windowEnd = to.AddDays(1).ToDateTime(TimeOnly.MinValue);
        var result = new List<Occurrence>();

        foreach (var item in events)
        {
            var duration = item.End - item.Start;
            for (var step = 0; ; step++)
            {
                // Каждое вхождение считается от первой даты, чтобы 31-е число не сползало на 28-е.
                var start = Shift(item.Start, item.Repeat, item.RepeatInterval * step);
                if (start >= windowEnd)
                {
                    break;
                }

                if (start + duration > windowStart)
                {
                    result.Add(new Occurrence(item.Id, item.Title, start, start + duration));
                }

                if (item.Repeat is null)
                {
                    break;
                }
            }
        }

        return result.OrderBy(o => o.Start).ThenBy(o => o.End).ToArray();
    }

    /// <summary>Пары пересекающихся событий. Касание границами конфликтом не считается.</summary>
    public static IReadOnlyList<Conflict> Conflicts(IReadOnlyList<Occurrence> occurrences)
    {
        ArgumentNullException.ThrowIfNull(occurrences);

        var ordered = occurrences.OrderBy(o => o.Start).ToArray();
        var result = new List<Conflict>();
        for (var i = 0; i < ordered.Length; i++)
        {
            for (var j = i + 1; j < ordered.Length && ordered[j].Start < ordered[i].End; j++)
            {
                result.Add(new Conflict(ordered[i], ordered[j]));
            }
        }

        return result;
    }

    public static IReadOnlyList<TimeSlot> FreeSlots(
        IEnumerable<Occurrence> occurrences,
        DateOnly day,
        TimeOnly dayStart,
        TimeOnly dayEnd,
        int minimumMinutes = 30)
    {
        ArgumentNullException.ThrowIfNull(occurrences);

        var cursor = day.ToDateTime(dayStart);
        var end = day.ToDateTime(dayEnd);
        var result = new List<TimeSlot>();

        foreach (var busy in occurrences.Where(o => o.End > cursor && o.Start < end).OrderBy(o => o.Start))
        {
            if ((busy.Start - cursor).TotalMinutes >= minimumMinutes)
            {
                result.Add(new TimeSlot(cursor, busy.Start));
            }

            if (busy.End > cursor)
            {
                cursor = busy.End;
            }
        }

        if ((end - cursor).TotalMinutes >= minimumMinutes)
        {
            result.Add(new TimeSlot(cursor, end));
        }

        return result;
    }

    private static DateTime Shift(DateTime anchor, RecurrenceFrequency? frequency, int count) => frequency switch
    {
        RecurrenceFrequency.Daily => anchor.AddDays(count),
        RecurrenceFrequency.Weekly => anchor.AddDays(7 * count),
        RecurrenceFrequency.Monthly => anchor.AddMonths(count),
        RecurrenceFrequency.Yearly => anchor.AddYears(count),
        _ => anchor,
    };
}

public sealed record DayTemplateBlock(string Title, TimeOnly Start, int Minutes);

public sealed record DayTemplate(string Name, IReadOnlyList<DayTemplateBlock> Blocks)
{
    public static IReadOnlyList<DayTemplate> BuiltIn { get; } =
    [
        new("Учебный день", [new("Учёба", new(9, 0), 180), new("Обед", new(12, 30), 60), new("Домашняя работа", new(15, 0), 120)]),
        new("Рабочий день", [new("Работа", new(9, 0), 240), new("Обед", new(13, 0), 60), new("Работа", new(14, 0), 240)]),
        new("Выходной", [new("Прогулка", new(10, 0), 90), new("Свободное время", new(15, 0), 180)]),
    ];

    /// <summary>Блоки шаблона на выбранную дату. Повторное применение не создаёт копий.</summary>
    public IReadOnlyList<CalendarEvent> ApplyTo(DateOnly date) =>
        Blocks.Select(block => new CalendarEvent
        {
            Id = Common.StableId.From(FormattableString.Invariant($"template:{Name}:{block.Title}:{block.Start.Ticks}:{date.DayNumber}")),
            Title = block.Title,
            Start = date.ToDateTime(block.Start),
            End = date.ToDateTime(block.Start).AddMinutes(block.Minutes),
            IsTimeBlock = true,
        }).ToArray();
}
