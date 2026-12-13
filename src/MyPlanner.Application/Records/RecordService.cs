using Microsoft.Extensions.Logging;
using MyPlanner.Domain.Common;
using MyPlanner.Domain.Personal;

namespace MyPlanner.Application.Records;

/// <summary>
/// Операции с документами. Бизнес-правила находятся в доменных типах;
/// сервис отвечает за порядок изменений и обработку сбоев хранилища.
/// </summary>
public sealed partial class RecordService(IDocumentStore store, ILogger<RecordService> logger) : IDisposable
{
    private static readonly DomainError StorageError = new("storage.failed", "Не удалось сохранить данные. Повторите попытку.");
    private static readonly DomainError NotFound = new("record.not_found", "Запись не найдена.");

    private readonly SemaphoreSlim _gate = new(1, 1);

    public async Task<Result<IReadOnlyList<T>>> ListAsync<T>(CancellationToken cancellationToken)
        where T : class, IDocument
    {
        try
        {
            return Result.Ok(await store.ListAsync<T>(cancellationToken).ConfigureAwait(false));
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            LogStorageFailure(logger, ex);
            return Result.Fail<IReadOnlyList<T>>(StorageError);
        }
    }

    public async Task<Result<Preferences>> GetPreferencesAsync(CancellationToken cancellationToken)
    {
        var list = await ListAsync<Preferences>(cancellationToken).ConfigureAwait(false);
        return list.IsSuccess
            ? Result.Ok(list.Value.Count > 0 ? list.Value[0] : new Preferences())
            : Result.Fail<Preferences>(list.Error);
    }

    public Task<Result> SaveAsync<T>(T document, CancellationToken cancellationToken)
        where T : class, IDocument =>
        SaveManyAsync<T>([document], cancellationToken);

    public Task<Result> SaveManyAsync<T>(IReadOnlyList<T> documents, CancellationToken cancellationToken)
        where T : class, IDocument =>
        MutateAsync(
            async () =>
            {
                await store.SaveAsync(documents, cancellationToken).ConfigureAwait(false);
                return Result.Ok();
            },
            cancellationToken);

    /// <summary>
    /// Читает документ, применяет изменение и сохраняет его без вмешательства других операций.
    /// Если документа ещё нет, используется <paramref name="create"/>.
    /// </summary>
    public Task<Result> ChangeAsync<T>(
        Guid id,
        Func<T, Result<T>> change,
        CancellationToken cancellationToken,
        Func<T>? create = null)
        where T : class, IDocument =>
        MutateAsync(
            async () =>
            {
                var all = await store.ListAsync<T>(cancellationToken).ConfigureAwait(false);
                var current = all.FirstOrDefault(d => d.Id == id) ?? create?.Invoke();
                if (current is null)
                {
                    return Result.Fail(NotFound);
                }

                var changed = change(current);
                if (changed.IsFailure)
                {
                    return Result.Fail(changed.Error);
                }

                await store.SaveAsync<T>([changed.Value], cancellationToken).ConfigureAwait(false);
                return Result.Ok();
            },
            cancellationToken);

    public Task<Result> DeleteAsync<T>(Guid id, CancellationToken cancellationToken)
        where T : class, IDocument =>
        MutateAsync(
            async () =>
            {
                await store.DeleteAsync<T>(id, cancellationToken).ConfigureAwait(false);
                return Result.Ok();
            },
            cancellationToken);

    public void Dispose() => _gate.Dispose();

    private async Task<Result> MutateAsync(Func<Task<Result>> action, CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            return await action().ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            LogStorageFailure(logger, ex);
            return Result.Fail(StorageError);
        }
        finally
        {
            _gate.Release();
        }
    }

    [LoggerMessage(Level = LogLevel.Error, EventId = 3003, Message = "Сбой операции с локальными записями")]
    private static partial void LogStorageFailure(ILogger logger, Exception exception);
}
