using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using MyPlanner.Application.Planning;
using MyPlanner.Domain.Planning;

namespace MyPlanner.Infrastructure.Persistence;

/// <summary>Задача хранится JSON-документом: один пользователь и небольшой объём позволяют фильтровать в памяти.</summary>
public sealed class PlanTaskRow
{
    public Guid Id { get; set; }

    public string Document { get; set; } = string.Empty;

    public DateTimeOffset UpdatedAtUtc { get; set; }
}

public sealed class FocusSessionRow
{
    public Guid Id { get; set; }

    public Guid? TaskId { get; set; }

    public int? PlannedMinutes { get; set; }

    public DateTimeOffset StartedAtUtc { get; set; }

    public DateTimeOffset? PausedAtUtc { get; set; }

    public long PausedSeconds { get; set; }

    public DateTimeOffset? EndedAtUtc { get; set; }

    public string? Category { get; set; }
}

public sealed class SqliteTaskStore(IDbContextFactory<AppDbContext> contextFactory) : ITaskStore
{
    public async Task<IReadOnlyList<PlanTask>> GetAllAsync(CancellationToken cancellationToken)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        var rows = await context.PlanTasks.AsNoTracking().ToListAsync(cancellationToken).ConfigureAwait(false);
        return rows.Select(row => Read(row.Document)).ToArray();
    }

    public async Task<PlanTask?> GetAsync(Guid id, CancellationToken cancellationToken)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        var row = await context.PlanTasks
            .AsNoTracking()
            .SingleOrDefaultAsync(x => x.Id == id, cancellationToken)
            .ConfigureAwait(false);
        return row is null ? null : Read(row.Document);
    }

    public async Task ApplyAsync(
        IReadOnlyList<PlanTask> upserts,
        IReadOnlyList<Guid> deletes,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(upserts);
        ArgumentNullException.ThrowIfNull(deletes);

        // Один SaveChanges выполняется в одной транзакции.
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        foreach (var task in upserts)
        {
            var row = await context.PlanTasks.FindAsync([task.Id], cancellationToken).ConfigureAwait(false);
            if (row is null)
            {
                row = new PlanTaskRow { Id = task.Id };
                context.PlanTasks.Add(row);
            }

            row.Document = JsonSerializer.Serialize(TaskDocument.From(task));
            row.UpdatedAtUtc = task.UpdatedAtUtc;
        }

        foreach (var id in deletes)
        {
            var row = await context.PlanTasks.FindAsync([id], cancellationToken).ConfigureAwait(false);
            if (row is not null)
            {
                context.PlanTasks.Remove(row);
            }
        }

        await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    private static PlanTask Read(string json) =>
        JsonSerializer.Deserialize<TaskDocument>(json)?.ToTask()
        ?? throw new InvalidDataException("В базе сохранена пустая задача.");

    private sealed record TaskDocument(
        Guid Id,
        string Title,
        string? Notes,
        int Priority,
        bool IsImportant,
        DateOnly? DueDate,
        TimeOnly? DueTime,
        int? EstimateMinutes,
        string? Project,
        string? Category,
        string[] Tags,
        int? RepeatFrequency,
        int RepeatInterval,
        bool RepeatFromCompletion,
        int Status,
        ChecklistItem[] Checklist,
        CarryOver[] CarryOvers,
        DateOnly? SeriesAnchor,
        bool NextSpawned,
        DateTimeOffset CreatedAtUtc,
        DateTimeOffset UpdatedAtUtc,
        DateTimeOffset? CompletedAtUtc,
        DateTimeOffset? ArchivedAtUtc,
        DateTimeOffset? DeletedAtUtc,
        int? ReminderMinutesBefore = null)
    {
        public static TaskDocument From(PlanTask task)
        {
            var d = task.Details;
            return new TaskDocument(
                task.Id, d.Title, d.Notes, (int)d.Priority, d.IsImportant, d.DueDate, d.DueTime, d.EstimateMinutes,
                d.Project, d.Category, [.. d.Tags],
                d.Recurrence is null ? null : (int)d.Recurrence.Frequency,
                d.Recurrence?.Interval ?? 0,
                d.Recurrence?.FromCompletion ?? false,
                (int)task.Status, [.. task.Checklist], [.. task.CarryOvers], task.SeriesAnchor, task.NextSpawned,
                task.CreatedAtUtc, task.UpdatedAtUtc, task.CompletedAtUtc, task.ArchivedAtUtc, task.DeletedAtUtc,
                d.ReminderMinutesBefore);
        }

        public PlanTask ToTask()
        {
            RecurrenceRule? recurrence = null;
            if (RepeatFrequency is { } frequency)
            {
                var rule = RecurrenceRule.Create((RecurrenceFrequency)frequency, RepeatInterval, RepeatFromCompletion);
                recurrence = rule.IsSuccess ? rule.Value : throw Corrupted();
            }

            var details = new TaskDraft
            {
                Title = Title,
                Notes = Notes,
                Priority = (PlanPriority)Priority,
                IsImportant = IsImportant,
                DueDate = DueDate,
                DueTime = DueTime,
                EstimateMinutes = EstimateMinutes,
                Project = Project,
                Category = Category,
                Tags = Tags ?? [],
                Recurrence = recurrence,
                ReminderMinutesBefore = ReminderMinutesBefore,
            }.Normalize();

            if (details.IsFailure || !Enum.IsDefined((PlanStatus)Status))
            {
                throw Corrupted();
            }

            return new PlanTask
            {
                Id = Id,
                Details = details.Value,
                Status = (PlanStatus)Status,
                Checklist = Checklist ?? [],
                CarryOvers = CarryOvers ?? [],
                SeriesAnchor = SeriesAnchor,
                NextSpawned = NextSpawned,
                CreatedAtUtc = CreatedAtUtc,
                UpdatedAtUtc = UpdatedAtUtc,
                CompletedAtUtc = CompletedAtUtc,
                ArchivedAtUtc = ArchivedAtUtc,
                DeletedAtUtc = DeletedAtUtc,
            };
        }

        private static InvalidDataException Corrupted() => new("В базе сохранена некорректная задача.");
    }
}

public sealed class SqliteFocusStore(IDbContextFactory<AppDbContext> contextFactory) : IFocusStore
{
    public async Task<FocusSession?> GetActiveAsync(CancellationToken cancellationToken)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        var row = await context.FocusSessions
            .AsNoTracking()
            .SingleOrDefaultAsync(x => x.EndedAtUtc == null, cancellationToken)
            .ConfigureAwait(false);
        return row is null ? null : ToSession(row);
    }

    public async Task<IReadOnlyList<FocusSession>> GetAllAsync(CancellationToken cancellationToken)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        var rows = await context.FocusSessions.AsNoTracking().ToListAsync(cancellationToken).ConfigureAwait(false);
        return rows.Select(ToSession).ToArray();
    }

    public async Task SaveAsync(FocusSession session, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(session);

        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        var row = await context.FocusSessions.FindAsync([session.Id], cancellationToken).ConfigureAwait(false);
        if (row is null)
        {
            row = new FocusSessionRow { Id = session.Id };
            context.FocusSessions.Add(row);
        }

        row.TaskId = session.TaskId;
        row.PlannedMinutes = session.PlannedMinutes;
        row.StartedAtUtc = session.StartedAtUtc;
        row.PausedAtUtc = session.PausedAtUtc;
        row.PausedSeconds = (long)session.PausedTotal.TotalSeconds;
        row.EndedAtUtc = session.EndedAtUtc;
        row.Category = session.Category;

        await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    private static FocusSession ToSession(FocusSessionRow row) => new()
    {
        Id = row.Id,
        TaskId = row.TaskId,
        PlannedMinutes = row.PlannedMinutes,
        StartedAtUtc = row.StartedAtUtc,
        PausedAtUtc = row.PausedAtUtc,
        PausedTotal = TimeSpan.FromSeconds(row.PausedSeconds),
        EndedAtUtc = row.EndedAtUtc,
        Category = row.Category,
    };
}
