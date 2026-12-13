using MyPlanner.Domain.Common;

namespace MyPlanner.Domain.People;

public enum Relation
{
    Family = 0,
    Friend = 1,
    Colleague = 2,
    Other = 3,
}

/// <summary>Человек и его ежегодная дата (день рождения). Год рождения необязателен.</summary>
public sealed record Person : IDocument
{
    public const int MaxNameLength = 100;
    public const int MaxReminderDays = 30;

    public required Guid Id { get; init; }

    public required string Name { get; init; }

    public Relation Relation { get; init; }

    public required int Month { get; init; }

    public required int Day { get; init; }

    public int? BirthYear { get; init; }

    public int RemindDaysBefore { get; init; } = 1;

    public static Result<Person> Create(string? name, Relation relation, int month, int day, int? birthYear, int remindDaysBefore = 1)
    {
        var trimmed = name?.Trim() ?? string.Empty;
        if (trimmed.Length is 0 or > MaxNameLength)
        {
            return Fail("person.name", $"Имя: от 1 до {MaxNameLength} символов.");
        }

        // 2000 — високосный год, поэтому 29 февраля считается допустимой датой.
        if (month is < 1 or > 12 || day < 1 || day > DateTime.DaysInMonth(birthYear is >= 1 and <= 9999 ? birthYear.Value : 2000, month))
        {
            return Fail("person.date", "Такой даты не существует.");
        }

        if (birthYear is < 1900 or > 2200)
        {
            return Fail("person.year", "Проверьте год рождения.");
        }

        if (remindDaysBefore is < 0 or > MaxReminderDays)
        {
            return Fail("person.reminder", $"Напомнить можно за 0–{MaxReminderDays} дней.");
        }

        return Result.Ok(new Person
        {
            Id = Guid.NewGuid(),
            Name = trimmed,
            Relation = relation,
            Month = month,
            Day = day,
            BirthYear = birthYear,
            RemindDaysBefore = remindDaysBefore,
        });
    }

    /// <summary>Дата в указанном году. 29 февраля в невисокосный год отмечается 28 февраля.</summary>
    public DateOnly DateIn(int year) => new(year, Month, Math.Min(Day, DateTime.DaysInMonth(year, Month)));

    /// <summary>Ближайшая дата, начиная с сегодняшней.</summary>
    public DateOnly Next(DateOnly today)
    {
        var thisYear = DateIn(today.Year);
        return thisYear >= today ? thisYear : DateIn(today.Year + 1);
    }

    /// <summary>Сколько лет исполняется в ближайшую дату.</summary>
    public int? TurningAge(DateOnly today) => BirthYear is { } year ? Next(today).Year - year : null;

    private static Result<Person> Fail(string code, string message) => Result.Fail<Person>(new DomainError(code, message));
}
