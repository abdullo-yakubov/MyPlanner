using Microsoft.Extensions.Logging;
using MyPlanner.Domain.Common;
using MyPlanner.Domain.Planning;

namespace MyPlanner.Application.Planning;

/// <summary>Таймер фокуса. Одновременно может идти только одна сессия.</summary>
public sealed partial class FocusService(IFocusStore store, TimeProvider timeProvider, ILogger<FocusService> logger) : IDisposable
{
    private static readonly DomainError StorageError = new("storage.failed", "Не удалось сохранить данные. Повторите попытку.");

    private readonly SemaphoreSlim _gate = new(1, 1);

    /// <summary>Незавершённая сессия, в том числе начатая до перезапуска приложения.</summary>
    public async Task<Result<FocusSession?>> GetActiveAsync(CancellationToken cancellationToken)
    {
        try
        {
            return Result.Ok(await store.GetActiveAsync(cancellationToken).ConfigureAwait(false));
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            LogStorageFailure(logger, ex);
            return Result.Fail<FocusSession?>(StorageError);
        }
    }

    public Task<Result<FocusSession>> StartAsync(Guid? taskId, int? plannedMinutes, CancellationToken cancellationToken) =>
        SaveAsync(
            active => active is null
                ? FocusSession.Start(taskId, plannedMinutes, timeProvider.GetUtcNow())
                : Result.Fail<FocusSession>(new DomainError("focus.already_active", "Сначала завершите текущую сессию.")),
            cancellationToken);

    public Task<Result<FocusSession>> StartAsync(
        Guid? taskId,
        int? plannedMinutes,
        string? category,
        CancellationToken cancellationToken) =>
        SaveAsync(
            active =>
            {
                if (active is not null)
                {
                    return Result.Fail<FocusSession>(new DomainError("focus.already_active", "Сначала завершите текущую сессию."));
                }

                var started = FocusSession.Start(taskId, plannedMinutes, timeProvider.GetUtcNow());
                return started.IsSuccess
                    ? Result.Ok(started.Value with { Category = string.IsNullOrWhiteSpace(category) ? null : category.Trim() })
                    : started;
            },
            cancellationToken);

    /// <summary>Добавляет прошедшее время вручную. Не затрагивает идущий таймер.</summary>
    public Task<Result<FocusSession>> AddManualAsync(
        Guid? taskId,
        string? category,
        int minutes,
        CancellationToken cancellationToken) =>
        SaveAsync(_ => FocusSession.Manual(taskId, category, minutes, timeProvider.GetUtcNow()), cancellationToken);

    /// <summary>Все сессии, новые сверху.</summary>
    public async Task<Result<IReadOnlyList<FocusSession>>> GetHistoryAsync(CancellationToken cancellationToken)
    {
        try
        {
            var sessions = await store.GetAllAsync(cancellationToken).ConfigureAwait(false);
            return Result.Ok<IReadOnlyList<FocusSession>>(sessions.OrderByDescending(s => s.StartedAtUtc).ToArray());
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            LogStorageFailure(logger, ex);
            return Result.Fail<IReadOnlyList<FocusSession>>(StorageError);
        }
    }

    public Task<Result<FocusSession>> PauseAsync(CancellationToken cancellationToken) =>
        SaveAsync(active => WithActive(active, s => s.Pause(timeProvider.GetUtcNow())), cancellationToken);

    public Task<Result<FocusSession>> ResumeAsync(CancellationToken cancellationToken) =>
        SaveAsync(active => WithActive(active, s => s.Resume(timeProvider.GetUtcNow())), cancellationToken);

    public Task<Result<FocusSession>> StopAsync(CancellationToken cancellationToken) =>
        SaveAsync(active => WithActive(active, s => s.Stop(timeProvider.GetUtcNow())), cancellationToken);

    /// <summary>Суммарное время фокуса по задаче. Каждый вызов считает заново, поэтому значение не удваивается.</summary>
    public async Task<Result<TimeSpan>> GetTimeSpentAsync(Guid taskId, CancellationToken cancellationToken)
    {
        try
        {
            var sessions = await store.GetAllAsync(cancellationToken).ConfigureAwait(false);
            var now = timeProvider.GetUtcNow();
            var ticks = sessions.Where(s => s.TaskId == taskId).Sum(s => s.Elapsed(now).Ticks);
            return Result.Ok(TimeSpan.FromTicks(ticks));
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            LogStorageFailure(logger, ex);
            return Result.Fail<TimeSpan>(StorageError);
        }
    }

    public void Dispose() => _gate.Dispose();

    private static Result<FocusSession> WithActive(FocusSession? active, Func<FocusSession, Result<FocusSession>> action) =>
        active is null
            ? Result.Fail<FocusSession>(new DomainError("focus.none_active", "Нет активной сессии."))
            : action(active);

    private async Task<Result<FocusSession>> SaveAsync(
        Func<FocusSession?, Result<FocusSession>> change,
        CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var active = await store.GetActiveAsync(cancellationToken).ConfigureAwait(false);
            var changed = change(active);
            if (changed.IsSuccess)
            {
                await store.SaveAsync(changed.Value, cancellationToken).ConfigureAwait(false);
            }

            return changed;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            LogStorageFailure(logger, ex);
            return Result.Fail<FocusSession>(StorageError);
        }
        finally
        {
            _gate.Release();
        }
    }

    [LoggerMessage(Level = LogLevel.Error, EventId = 3002, Message = "Сбой операции таймера фокуса")]
    private static partial void LogStorageFailure(ILogger logger, Exception exception);
}
