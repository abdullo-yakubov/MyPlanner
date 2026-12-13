using MyPlanner.Domain.Common;
using MyPlanner.Domain.Planning;

namespace MyPlanner.Domain.Scheduling;

/// <summary>Событие или временной блок. Время хранится местное (часовой пояс приложения).</summary>
public sealed record CalendarEvent : IDocument
{
    public const int MaxTitleLength = 200;
    public static readonly TimeSpan MaxDuration = TimeSpan.FromDays(7);

    public required Guid Id { get; init; }

    public required string Title { get; init; }

    public required DateTime Start { get; init; }

    public required DateTime End { get; init; }

    public RecurrenceFrequency? Repeat { get; init; }

    public int RepeatInterval { get; init; } = 1;

    public Guid? TaskId { get; init; }

    public string? Project { get; init; }

    public bool IsTimeBlock { get; init; }

    public Result<CalendarEvent> Validate()
    {
        var title = Title?.Trim() ?? string.Empty;
        if (title.Length is 0 or > MaxTitleLength)
        {
            return Fail("event.title", $"Название события: от 1 до {MaxTitleLength} символов.");
        }

        if (End <= Start)
        {
            return Fail("event.range", "Окончание должно быть позже начала.");
        }

        if (End - Start > MaxDuration)
        {
            return Fail("event.too_long", "Событие не может длиться больше недели.");
        }

        if (RepeatInterval is < 1 or > RecurrenceRule.MaxInterval || (Repeat is { } r && !Enum.IsDefined(r)))
        {
            return Fail("event.repeat", "Некорректные параметры повтора.");
        }

        return Result.Ok(this with
        {
            Title = title,
            Project = string.IsNullOrWhiteSpace(Project) ? null : Project.Trim(),
        });
    }

    /// <summary>Переносит событие, сохраняя длительность.</summary>
    public CalendarEvent MoveTo(DateTime newStart) => this with { Start = newStart, End = newStart + (End - Start) };

    private static Result<CalendarEvent> Fail(string code, string message) =>
        Result.Fail<CalendarEvent>(new DomainError(code, message));
}
