using MyPlanner.Domain.Common;

namespace MyPlanner.Domain.Planning;

public enum PlanStatus
{
    Todo = 0,
    InProgress = 1,
    Done = 2,
}

public sealed record ChecklistItem(Guid Id, string Title, bool IsDone);

/// <summary>Запись истории переносов задачи.</summary>
public sealed record CarryOver(DateOnly? From, DateOnly? To, DateTimeOffset MovedAtUtc);

/// <summary>Результат выполнения задачи: выполненная задача и, для повторяющейся, следующий экземпляр.</summary>
public sealed record TaskCompletion(PlanTask Completed, PlanTask? Next);

/// <summary>Задача. Неизменяемый объект: каждое действие возвращает новое состояние, что позволяет отменить его.</summary>
public sealed record PlanTask
{
    public const int MaxChecklistItems = 100;

    public required Guid Id { get; init; }

    public required TaskDraft Details { get; init; }

    public PlanStatus Status { get; init; }

    public IReadOnlyList<ChecklistItem> Checklist { get; init; } = [];

    public IReadOnlyList<CarryOver> CarryOvers { get; init; } = [];

    /// <summary>Первая дата серии. От неё считаются повторы, чтобы «31-е число» не сползало на 28-е.</summary>
    public DateOnly? SeriesAnchor { get; init; }

    /// <summary>Следующий экземпляр серии уже создан. Защищает от дубликатов при повторном выполнении.</summary>
    public bool NextSpawned { get; init; }

    public required DateTimeOffset CreatedAtUtc { get; init; }

    public required DateTimeOffset UpdatedAtUtc { get; init; }

    public DateTimeOffset? CompletedAtUtc { get; init; }

    public DateTimeOffset? ArchivedAtUtc { get; init; }

    public DateTimeOffset? DeletedAtUtc { get; init; }

    public bool IsArchived => ArchivedAtUtc is not null;

    public bool IsDeleted => DeletedAtUtc is not null;

    public static Result<PlanTask> Create(TaskDraft draft, DateTimeOffset nowUtc)
    {
        ArgumentNullException.ThrowIfNull(draft);
        var normalized = draft.Normalize();
        if (normalized.IsFailure)
        {
            return Result.Fail<PlanTask>(normalized.Error);
        }

        return Result.Ok(new PlanTask
        {
            Id = Guid.NewGuid(),
            Details = normalized.Value,
            SeriesAnchor = normalized.Value.Recurrence is null ? null : normalized.Value.DueDate,
            CreatedAtUtc = nowUtc,
            UpdatedAtUtc = nowUtc,
        });
    }

    public Result<PlanTask> Edit(TaskDraft draft, DateTimeOffset nowUtc)
    {
        ArgumentNullException.ThrowIfNull(draft);
        if (IsDeleted)
        {
            return Fail("task.deleted", "Задача в корзине. Сначала восстановите её.");
        }

        var normalized = draft.Normalize();
        if (normalized.IsFailure)
        {
            return Result.Fail<PlanTask>(normalized.Error);
        }

        var next = normalized.Value;
        var seriesChanged = next.Recurrence != Details.Recurrence || next.DueDate != Details.DueDate;
        return Result.Ok(this with
        {
            Details = next,
            SeriesAnchor = next.Recurrence is null ? null : seriesChanged ? next.DueDate : SeriesAnchor,
            CarryOvers = next.DueDate == Details.DueDate
                ? CarryOvers
                : [.. CarryOvers, new CarryOver(Details.DueDate, next.DueDate, nowUtc)],
            UpdatedAtUtc = nowUtc,
        });
    }

    public Result<TaskCompletion> Complete(DateOnly today, DateTimeOffset nowUtc)
    {
        if (IsDeleted || IsArchived)
        {
            return Result.Fail<TaskCompletion>(new DomainError("task.inactive", "Задача в архиве или корзине."));
        }

        if (Status == PlanStatus.Done)
        {
            return Result.Fail<TaskCompletion>(new DomainError("task.already_done", "Задача уже выполнена."));
        }

        PlanTask? next = null;
        if (Details is { Recurrence: { } rule, DueDate: { } due } && !NextSpawned)
        {
            var anchor = SeriesAnchor ?? due;

            // Выполнение заранее не должно создавать экземпляр на ту же или более раннюю дату.
            var after = rule.FromCompletion || today > due ? today : due;
            next = new PlanTask
            {
                Id = Guid.NewGuid(),
                Details = Details with { DueDate = rule.NextOccurrence(anchor, today, after) },
                SeriesAnchor = anchor,
                Checklist = Checklist.Select(item => item with { Id = Guid.NewGuid(), IsDone = false }).ToArray(),
                CreatedAtUtc = nowUtc,
                UpdatedAtUtc = nowUtc,
            };
        }

        var completed = this with
        {
            Status = PlanStatus.Done,
            CompletedAtUtc = nowUtc,
            NextSpawned = NextSpawned || next is not null,
            UpdatedAtUtc = nowUtc,
        };

        return Result.Ok(new TaskCompletion(completed, next));
    }

    /// <summary>Перемещение между колонками «К выполнению» и «В работе», а также повторное открытие выполненной.</summary>
    public Result<PlanTask> MoveTo(PlanStatus status, DateTimeOffset nowUtc)
    {
        if (IsDeleted || IsArchived)
        {
            return Fail("task.inactive", "Задача в архиве или корзине.");
        }

        if (status is not (PlanStatus.Todo or PlanStatus.InProgress))
        {
            return Fail("task.status.invalid", "Для выполнения задачи используйте действие «Выполнить».");
        }

        return Result.Ok(this with { Status = status, CompletedAtUtc = null, UpdatedAtUtc = nowUtc });
    }

    public Result<PlanTask> Reschedule(DateOnly? newDate, DateTimeOffset nowUtc)
    {
        if (Status == PlanStatus.Done || IsDeleted || IsArchived)
        {
            return Fail("task.inactive", "Перенести можно только активную задачу.");
        }

        if (newDate is null && Details.Recurrence is not null)
        {
            return Fail("task.recurrence.date_required", "Для повторяющейся задачи нужна дата.");
        }

        if (newDate == Details.DueDate)
        {
            return Result.Ok(this);
        }

        return Result.Ok(this with
        {
            Details = Details with
            {
                DueDate = newDate,
                DueTime = newDate is null ? null : Details.DueTime,
                ReminderMinutesBefore = newDate is null ? null : Details.ReminderMinutesBefore,
            },
            CarryOvers = [.. CarryOvers, new CarryOver(Details.DueDate, newDate, nowUtc)],
            UpdatedAtUtc = nowUtc,
        });
    }

    public Result<PlanTask> AddChecklistItem(string? title, DateTimeOffset nowUtc)
    {
        var trimmed = title?.Trim() ?? string.Empty;
        if (trimmed.Length is 0 or > TaskDraft.MaxTitleLength)
        {
            return Fail("task.checklist.title", $"Пункт должен содержать от 1 до {TaskDraft.MaxTitleLength} символов.");
        }

        if (Checklist.Count >= MaxChecklistItems)
        {
            return Fail("task.checklist.too_many", $"Не больше {MaxChecklistItems} пунктов.");
        }

        return Result.Ok(this with
        {
            Checklist = [.. Checklist, new ChecklistItem(Guid.NewGuid(), trimmed, false)],
            UpdatedAtUtc = nowUtc,
        });
    }

    public Result<PlanTask> ToggleChecklistItem(Guid itemId, DateTimeOffset nowUtc)
    {
        if (!Checklist.Any(item => item.Id == itemId))
        {
            return Fail("task.checklist.not_found", "Пункт не найден.");
        }

        return Result.Ok(this with
        {
            Checklist = Checklist.Select(item => item.Id == itemId ? item with { IsDone = !item.IsDone } : item).ToArray(),
            UpdatedAtUtc = nowUtc,
        });
    }

    public Result<PlanTask> RemoveChecklistItem(Guid itemId, DateTimeOffset nowUtc)
    {
        if (!Checklist.Any(item => item.Id == itemId))
        {
            return Fail("task.checklist.not_found", "Пункт не найден.");
        }

        return Result.Ok(this with
        {
            Checklist = Checklist.Where(item => item.Id != itemId).ToArray(),
            UpdatedAtUtc = nowUtc,
        });
    }

    public PlanTask Archive(DateTimeOffset nowUtc) =>
        this with { ArchivedAtUtc = nowUtc, UpdatedAtUtc = nowUtc };

    public PlanTask MoveToTrash(DateTimeOffset nowUtc) =>
        this with { DeletedAtUtc = nowUtc, UpdatedAtUtc = nowUtc };

    public PlanTask Restore(DateTimeOffset nowUtc) =>
        this with { ArchivedAtUtc = null, DeletedAtUtc = null, UpdatedAtUtc = nowUtc };

    private static Result<PlanTask> Fail(string code, string message) =>
        Result.Fail<PlanTask>(new DomainError(code, message));
}
