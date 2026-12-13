using Microsoft.Extensions.Logging;
using MyPlanner.Domain.Common;
using MyPlanner.Domain.Planning;
using MyPlanner.Domain.Time;

namespace MyPlanner.Application.Planning;

/// <summary>
/// Операции с задачами. Изменения выполняются по одному, чтобы двойное нажатие не создало дубликат.
/// Последнее изменение можно отменить, пока приложение не закрыто.
/// </summary>
public sealed partial class TaskService(ITaskStore store, TimeProvider timeProvider, ILogger<TaskService> logger) : IDisposable
{
    private static readonly DomainError StorageError = new("storage.failed", "Не удалось сохранить данные. Повторите попытку.");
    private static readonly DomainError NotFound = new("task.not_found", "Задача не найдена.");

    private readonly SemaphoreSlim _gate = new(1, 1);
    private UndoStep? _undo;

    public bool CanUndo => _undo is not null;

    public DateOnly Today =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(timeProvider.GetUtcNow(), AppTimeZone.Zone).DateTime);

    /// <summary>Разбирает строку быстрого ввода без сохранения.</summary>
    public Result<TaskDraft> ParseQuickInput(string? input) => QuickInputParser.Parse(input, Today);

    public async Task<Result<IReadOnlyList<PlanTask>>> QueryAsync(TaskQuery query, CancellationToken cancellationToken)
    {
        try
        {
            var tasks = await store.GetAllAsync(cancellationToken).ConfigureAwait(false);
            return Result.Ok(TaskViews.Apply(tasks, query, Today));
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            LogStorageFailure(logger, ex);
            return Result.Fail<IReadOnlyList<PlanTask>>(StorageError);
        }
    }

    /// <summary>Все задачи, включая выполненные, архивные и удалённые.</summary>
    public async Task<Result<IReadOnlyList<PlanTask>>> GetAllAsync(CancellationToken cancellationToken)
    {
        try
        {
            return Result.Ok(await store.GetAllAsync(cancellationToken).ConfigureAwait(false));
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            LogStorageFailure(logger, ex);
            return Result.Fail<IReadOnlyList<PlanTask>>(StorageError);
        }
    }

    public Task<Result<PlanTask>> CreateFromTemplateAsync(
        TaskTemplate template,
        DateOnly? dueDate,
        CancellationToken cancellationToken) =>
        MutateAsync(
            async () =>
            {
                var now = timeProvider.GetUtcNow();
                var created = PlanTask.Create(template.ToDraft(dueDate), now);
                foreach (var item in template.Checklist)
                {
                    created = created.IsSuccess ? created.Value.AddChecklistItem(item, now) : created;
                }

                if (created.IsFailure)
                {
                    return created;
                }

                await store.ApplyAsync([created.Value], [], cancellationToken).ConfigureAwait(false);
                _undo = new UndoStep([], [created.Value.Id]);
                return created;
            },
            cancellationToken);

    public Task<Result<PlanTask>> RemoveChecklistItemAsync(Guid id, Guid itemId, CancellationToken cancellationToken) =>
        ChangeAsync(id, task => task.RemoveChecklistItem(itemId, timeProvider.GetUtcNow()), cancellationToken);

    public Task<Result<PlanTask>> CreateAsync(TaskDraft draft, CancellationToken cancellationToken) =>
        MutateAsync(
            async () =>
            {
                var created = PlanTask.Create(draft, timeProvider.GetUtcNow());
                if (created.IsFailure)
                {
                    return Result.Fail<PlanTask>(created.Error);
                }

                await store.ApplyAsync([created.Value], [], cancellationToken).ConfigureAwait(false);
                _undo = new UndoStep([], [created.Value.Id]);
                return created;
            },
            cancellationToken);

    public Task<Result<PlanTask>> UpdateAsync(Guid id, TaskDraft draft, CancellationToken cancellationToken) =>
        ChangeAsync(id, task => task.Edit(draft, timeProvider.GetUtcNow()), cancellationToken);

    public Task<Result<PlanTask>> MoveToAsync(Guid id, PlanStatus status, CancellationToken cancellationToken) =>
        ChangeAsync(id, task => task.MoveTo(status, timeProvider.GetUtcNow()), cancellationToken);

    public Task<Result<PlanTask>> RescheduleAsync(Guid id, DateOnly? newDate, CancellationToken cancellationToken) =>
        ChangeAsync(id, task => task.Reschedule(newDate, timeProvider.GetUtcNow()), cancellationToken);

    public Task<Result<PlanTask>> AddChecklistItemAsync(Guid id, string? title, CancellationToken cancellationToken) =>
        ChangeAsync(id, task => task.AddChecklistItem(title, timeProvider.GetUtcNow()), cancellationToken);

    public Task<Result<PlanTask>> ToggleChecklistItemAsync(Guid id, Guid itemId, CancellationToken cancellationToken) =>
        ChangeAsync(id, task => task.ToggleChecklistItem(itemId, timeProvider.GetUtcNow()), cancellationToken);

    public Task<Result<PlanTask>> ArchiveAsync(Guid id, CancellationToken cancellationToken) =>
        ChangeAsync(id, task => Result.Ok(task.Archive(timeProvider.GetUtcNow())), cancellationToken);

    public Task<Result<PlanTask>> MoveToTrashAsync(Guid id, CancellationToken cancellationToken) =>
        ChangeAsync(id, task => Result.Ok(task.MoveToTrash(timeProvider.GetUtcNow())), cancellationToken);

    public Task<Result<PlanTask>> RestoreAsync(Guid id, CancellationToken cancellationToken) =>
        ChangeAsync(id, task => Result.Ok(task.Restore(timeProvider.GetUtcNow())), cancellationToken);

    public Task<Result<PlanTask>> CompleteAsync(Guid id, CancellationToken cancellationToken) =>
        MutateAsync(
            async () =>
            {
                var task = await store.GetAsync(id, cancellationToken).ConfigureAwait(false);
                if (task is null)
                {
                    return Result.Fail<PlanTask>(NotFound);
                }

                var completion = task.Complete(Today, timeProvider.GetUtcNow());
                if (completion.IsFailure)
                {
                    return Result.Fail<PlanTask>(completion.Error);
                }

                var (completed, next) = completion.Value;
                PlanTask[] upserts = next is null ? [completed] : [completed, next];
                await store.ApplyAsync(upserts, [], cancellationToken).ConfigureAwait(false);
                _undo = new UndoStep([task], next is null ? [] : [next.Id]);
                return Result.Ok(completed);
            },
            cancellationToken);

    /// <summary>Окончательно удаляет задачу из корзины. Это действие отменить нельзя.</summary>
    public Task<Result<PlanTask>> DeletePermanentlyAsync(Guid id, CancellationToken cancellationToken) =>
        MutateAsync(
            async () =>
            {
                var task = await store.GetAsync(id, cancellationToken).ConfigureAwait(false);
                if (task is null)
                {
                    return Result.Fail<PlanTask>(NotFound);
                }

                if (!task.IsDeleted)
                {
                    return Result.Fail<PlanTask>(new DomainError("task.not_in_trash", "Сначала переместите задачу в корзину."));
                }

                await store.ApplyAsync([], [id], cancellationToken).ConfigureAwait(false);
                _undo = null;
                return Result.Ok(task);
            },
            cancellationToken);

    public async Task<Result> UndoAsync(CancellationToken cancellationToken)
    {
        var undone = await MutateAsync(
            async () =>
            {
                if (_undo is not { } step)
                {
                    return Result.Fail<bool>(new DomainError("task.nothing_to_undo", "Нечего отменять."));
                }

                await store.ApplyAsync(step.Restore, step.Delete, cancellationToken).ConfigureAwait(false);
                _undo = null;
                return Result.Ok(true);
            },
            cancellationToken).ConfigureAwait(false);

        return undone.IsSuccess ? Result.Ok() : Result.Fail(undone.Error);
    }

    public void Dispose() => _gate.Dispose();

    private Task<Result<PlanTask>> ChangeAsync(
        Guid id,
        Func<PlanTask, Result<PlanTask>> change,
        CancellationToken cancellationToken) =>
        MutateAsync(
            async () =>
            {
                var task = await store.GetAsync(id, cancellationToken).ConfigureAwait(false);
                if (task is null)
                {
                    return Result.Fail<PlanTask>(NotFound);
                }

                var changed = change(task);
                if (changed.IsFailure)
                {
                    return changed;
                }

                await store.ApplyAsync([changed.Value], [], cancellationToken).ConfigureAwait(false);
                _undo = new UndoStep([task], []);
                return changed;
            },
            cancellationToken);

    private async Task<Result<T>> MutateAsync<T>(Func<Task<Result<T>>> action, CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            return await action().ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            LogStorageFailure(logger, ex);
            return Result.Fail<T>(StorageError);
        }
        finally
        {
            _gate.Release();
        }
    }

    [LoggerMessage(Level = LogLevel.Error, EventId = 3001, Message = "Сбой операции с задачами")]
    private static partial void LogStorageFailure(ILogger logger, Exception exception);

    private sealed record UndoStep(IReadOnlyList<PlanTask> Restore, IReadOnlyList<Guid> Delete);
}
