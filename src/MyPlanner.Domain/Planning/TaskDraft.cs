using MyPlanner.Domain.Common;

namespace MyPlanner.Domain.Planning;

public enum PlanPriority
{
    None = 0,
    Low = 1,
    Medium = 2,
    High = 3,
}

/// <summary>
/// Редактируемые пользователем поля задачи. Используется формой создания, изменения и разбором быстрого ввода:
/// черновик можно показать пользователю до сохранения.
/// </summary>
public sealed record TaskDraft
{
    public const int MaxTitleLength = 200;
    public const int MaxNotesLength = 4000;
    public const int MaxLabelLength = 50;
    public const int MaxTags = 20;
    public const int MaxEstimateMinutes = 24 * 60;

    public required string Title { get; init; }

    public string? Notes { get; init; }

    public PlanPriority Priority { get; init; }

    public bool IsImportant { get; init; }

    public DateOnly? DueDate { get; init; }

    public TimeOnly? DueTime { get; init; }

    public int? EstimateMinutes { get; init; }

    public string? Project { get; init; }

    public string? Category { get; init; }

    public IReadOnlyList<string> Tags { get; init; } = [];

    public RecurrenceRule? Recurrence { get; init; }

    /// <summary>За сколько минут до срока напомнить. null — без напоминания.</summary>
    public int? ReminderMinutesBefore { get; init; }

    /// <summary>Проверяет черновик и возвращает нормализованную копию: без лишних пробелов и повторяющихся тегов.</summary>
    public Result<TaskDraft> Normalize()
    {
        var title = Title?.Trim() ?? string.Empty;
        if (title.Length == 0)
        {
            return Fail("task.title.empty", "Введите название задачи.");
        }

        if (title.Length > MaxTitleLength)
        {
            return Fail("task.title.too_long", $"Название не должно быть длиннее {MaxTitleLength} символов.");
        }

        var notes = Blank(Notes);
        if (notes?.Length > MaxNotesLength)
        {
            return Fail("task.notes.too_long", $"Описание не должно быть длиннее {MaxNotesLength} символов.");
        }

        var project = Blank(Project);
        var category = Blank(Category);
        var tags = Tags
            .Select(tag => tag.Trim())
            .Where(tag => tag.Length > 0)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();

        if (tags.Length > MaxTags)
        {
            return Fail("task.tags.too_many", $"Не больше {MaxTags} тегов.");
        }

        if (project?.Length > MaxLabelLength || category?.Length > MaxLabelLength || tags.Any(t => t.Length > MaxLabelLength))
        {
            return Fail("task.label.too_long", $"Проект, категория и тег — не длиннее {MaxLabelLength} символов.");
        }

        if (!Enum.IsDefined(Priority))
        {
            return Fail("task.priority.invalid", "Неизвестный приоритет.");
        }

        if (EstimateMinutes is < 1 or > MaxEstimateMinutes)
        {
            return Fail("task.estimate.range", "Оценка времени должна быть от 1 минуты до 24 часов.");
        }

        if (DueDate is null && DueTime is not null)
        {
            return Fail("task.due.time_without_date", "Укажите дату для выбранного времени.");
        }

        if (DueDate is null && Recurrence is not null)
        {
            return Fail("task.recurrence.date_required", "Для повторяющейся задачи нужна дата.");
        }

        if (ReminderMinutesBefore is < 0 or > 7 * 24 * 60)
        {
            return Fail("task.reminder.range", "Напомнить можно не раньше чем за неделю.");
        }

        if (DueDate is null && ReminderMinutesBefore is not null)
        {
            return Fail("task.reminder.date_required", "Для напоминания нужна дата.");
        }

        return Result.Ok(this with
        {
            Title = title,
            Notes = notes,
            Project = project,
            Category = category,
            Tags = tags,
        });
    }

    private static string? Blank(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static Result<TaskDraft> Fail(string code, string message) =>
        Result.Fail<TaskDraft>(new DomainError(code, message));
}
