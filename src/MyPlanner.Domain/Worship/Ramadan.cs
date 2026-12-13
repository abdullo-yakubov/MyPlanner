using System.Globalization;
using MyPlanner.Domain.Common;

namespace MyPlanner.Domain.Worship;

public enum FastStatus
{
    Fasted = 0,
    Missed = 1,
}

/// <summary>
/// Период Рамадана и дневник поста. Даты задаёт пользователь: расчётные даты — только предварительные
/// и должны быть подтверждены по объявлению местных религиозных органов.
/// </summary>
public sealed record RamadanPlan : IDocument
{
    public const int MaxDays = 31;
    public const int MaxLeadMinutes = 180;

    public required Guid Id { get; init; }

    public required DateOnly Start { get; init; }

    public required DateOnly End { get; init; }

    public bool IsConfirmed { get; init; }

    public int SuhoorLeadMinutes { get; init; } = 45;

    public int IftarLeadMinutes { get; init; } = 15;

    public IReadOnlyDictionary<DateOnly, FastStatus> Days { get; init; } = new Dictionary<DateOnly, FastStatus>();

    /// <summary>Пропущенный день → дата, когда пользователь его восполнил. Восполнение отмечает только пользователь.</summary>
    public IReadOnlyDictionary<DateOnly, DateOnly> MadeUp { get; init; } = new Dictionary<DateOnly, DateOnly>();

    public bool Contains(DateOnly date) => date >= Start && date <= End;

    public IEnumerable<DateOnly> AllDays()
    {
        for (var date = Start; date <= End; date = date.AddDays(1))
        {
            yield return date;
        }
    }

    public IReadOnlyList<DateOnly> AwaitingMakeUp =>
        Days.Where(d => d.Value == FastStatus.Missed && !MadeUp.ContainsKey(d.Key)).Select(d => d.Key).Order().ToArray();

    public static Result<RamadanPlan> Create(DateOnly start, DateOnly end, bool isConfirmed)
    {
        if (end < start || end.DayNumber - start.DayNumber + 1 > MaxDays)
        {
            return Result.Fail<RamadanPlan>(new DomainError(
                "ramadan.range",
                $"Окончание должно быть не раньше начала, период — не длиннее {MaxDays} дней."));
        }

        return Result.Ok(new RamadanPlan
        {
            Id = StableId.From(FormattableString.Invariant($"ramadan:{start.Year}:{(start.Month > 6 ? 2 : 1)}")),
            Start = start,
            End = end,
            IsConfirmed = isConfirmed,
        });
    }

    /// <summary>Ближайший текущий или будущий Рамадан по календарю Умм аль-Кура. Всегда не подтверждён.</summary>
    public static RamadanPlan Preliminary(DateOnly today)
    {
        var calendar = new UmAlQuraCalendar();
        var year = calendar.GetYear(today.ToDateTime(TimeOnly.MinValue));
        while (true)
        {
            var start = DateOnly.FromDateTime(calendar.ToDateTime(year, 9, 1, 0, 0, 0, 0));
            var end = start.AddDays(calendar.GetDaysInMonth(year, 9) - 1);
            if (end >= today)
            {
                return Create(start, end, isConfirmed: false).Value;
            }

            year++;
        }
    }

    public Result<RamadanPlan> Mark(DateOnly date, FastStatus? status, DateOnly today)
    {
        if (!Contains(date) || date > today)
        {
            return Result.Fail<RamadanPlan>(new DomainError("ramadan.day", "Отмечать можно только прошедшие дни Рамадана."));
        }

        var days = Days.ToDictionary(p => p.Key, p => p.Value);
        var madeUp = MadeUp.ToDictionary(p => p.Key, p => p.Value);
        if (status is { } value)
        {
            days[date] = value;
        }
        else
        {
            days.Remove(date);
        }

        if (status != FastStatus.Missed)
        {
            madeUp.Remove(date);
        }

        return Result.Ok(this with { Days = days, MadeUp = madeUp });
    }

    public Result<RamadanPlan> MakeUp(DateOnly missed, DateOnly madeUpOn)
    {
        if (!Days.TryGetValue(missed, out var status) || status != FastStatus.Missed)
        {
            return Result.Fail<RamadanPlan>(new DomainError("ramadan.makeup", "Этот день не отмечен как пропущенный."));
        }

        var madeUp = MadeUp.ToDictionary(p => p.Key, p => p.Value);
        madeUp[missed] = madeUpOn;
        return Result.Ok(this with { MadeUp = madeUp });
    }
}
