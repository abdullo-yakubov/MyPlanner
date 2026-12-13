using MyPlanner.Domain.Common;

namespace MyPlanner.Domain.Planning;

/// <summary>Шаблон задачи с чек-листом.</summary>
public sealed record TaskTemplate : IDocument
{
    public required Guid Id { get; init; }

    public required string Title { get; init; }

    public PlanPriority Priority { get; init; }

    public int? EstimateMinutes { get; init; }

    public string? Project { get; init; }

    public IReadOnlyList<string> Tags { get; init; } = [];

    public IReadOnlyList<string> Checklist { get; init; } = [];

    public static TaskTemplate From(PlanTask task)
    {
        ArgumentNullException.ThrowIfNull(task);
        return new TaskTemplate
        {
            Id = StableId.From($"task-template:{task.Id:N}"),
            Title = task.Details.Title,
            Priority = task.Details.Priority,
            EstimateMinutes = task.Details.EstimateMinutes,
            Project = task.Details.Project,
            Tags = task.Details.Tags,
            Checklist = task.Checklist.Select(i => i.Title).ToArray(),
        };
    }

    public TaskDraft ToDraft(DateOnly? dueDate) => new()
    {
        Title = Title,
        Priority = Priority,
        EstimateMinutes = EstimateMinutes,
        Project = Project,
        Tags = Tags,
        DueDate = dueDate,
    };
}

public static class TaskRules
{
    public const int PostponeLimit = 3;
    private static readonly TimeOnly DefaultReminderTime = new(9, 0);

    /// <summary>Задачу переносили вперёд несколько раз — стоит изменить её или разделить.</summary>
    public static bool NeedsRethink(PlanTask task)
    {
        ArgumentNullException.ThrowIfNull(task);
        return task.Status != PlanStatus.Done && task.CarryOvers.Count(c => c.To > c.From) >= PostponeLimit;
    }

    /// <summary>Момент напоминания по местному времени. Без времени срока считается от 09:00.</summary>
    public static DateTime? ReminderAt(PlanTask task)
    {
        ArgumentNullException.ThrowIfNull(task);
        return task.Details is { ReminderMinutesBefore: { } before, DueDate: { } date }
            ? date.ToDateTime(task.Details.DueTime ?? DefaultReminderTime).AddMinutes(-before)
            : null;
    }

    public static IReadOnlyList<PlanTask> DueReminders(IEnumerable<PlanTask> tasks, DateTime localNow) =>
        tasks.Where(t => t.Status != PlanStatus.Done && !t.IsArchived && !t.IsDeleted && ReminderAt(t) <= localNow)
            .OrderBy(ReminderAt)
            .ToArray();
}
