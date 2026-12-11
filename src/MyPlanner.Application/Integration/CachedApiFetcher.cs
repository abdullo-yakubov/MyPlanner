using System.Collections.Concurrent;
using MyPlanner.Domain.Common;

namespace MyPlanner.Application.Integration;

/// <summary>Результат получения данных. <see cref="IsStale"/> = true означает, что показан сохранённый ответ, потому что обновление не удалось.</summary>
public sealed record FetchOutcome<T>(T Value, DateTimeOffset FetchedAt, bool IsStale, DomainError? StaleReason);

/// <summary>Объединяет одинаковые одновременные запросы: при параллельных вызовах с тем же ключом выполняется один HTTP-запрос.</summary>
public sealed class InFlightRequests
{
    private readonly Lock _gate = new();
    private readonly Dictionary<string, TaskCompletionSource<Result<string>>> _pending = new(StringComparer.Ordinal);

    public Task<Result<string>> RunAsync(
        string key,
        Func<CancellationToken, Task<Result<string>>> fetch,
        CancellationToken cancellationToken)
    {
        TaskCompletionSource<Result<string>> tcs;
        var owner = false;

        lock (_gate)
        {
            if (_pending.TryGetValue(key, out var existing))
            {
                tcs = existing;
            }
            else
            {
                tcs = new TaskCompletionSource<Result<string>>(TaskCreationOptions.RunContinuationsAsynchronously);
                _pending[key] = tcs;
                owner = true;
            }
        }

        if (owner)
        {
            // Запрос не привязан к токену первого вызывающего, чтобы отмена одного экрана не отменяла общий результат.
            _ = ExecuteAsync(key, tcs, fetch);
        }

        return tcs.Task.WaitAsync(cancellationToken);
    }

    private async Task ExecuteAsync(
        string key,
        TaskCompletionSource<Result<string>> tcs,
        Func<CancellationToken, Task<Result<string>>> fetch)
    {
        try
        {
            tcs.TrySetResult(await fetch(CancellationToken.None).ConfigureAwait(false));
        }
        catch (Exception ex)
        {
            tcs.TrySetException(ex);
        }
        finally
        {
            lock (_gate)
            {
                _pending.Remove(key);
            }
        }
    }
}

/// <summary>Общая логика: свежий кэш по TTL → сеть → при ошибке последний сохранённый ответ с признаком stale.</summary>
public sealed class CachedApiFetcher(
    IJsonApiClient client,
    IApiResponseCache cache,
    InFlightRequests inFlight,
    TimeProvider timeProvider)
{
    public async Task<Result<FetchOutcome<T>>> GetAsync<T>(
        string cacheKey,
        Uri uri,
        TimeSpan ttl,
        Func<string, DateTimeOffset, Result<T>> parse,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(uri);
        ArgumentNullException.ThrowIfNull(parse);

        var now = timeProvider.GetUtcNow();
        var cached = await ReadCacheAsync(cacheKey, cancellationToken).ConfigureAwait(false);

        if (cached is not null && now - cached.FetchedAt < ttl && cached.FetchedAt <= now)
        {
            var fresh = parse(cached.Body, cached.FetchedAt);
            if (fresh.IsSuccess)
            {
                return Result.Ok(new FetchOutcome<T>(fresh.Value, cached.FetchedAt, IsStale: false, StaleReason: null));
            }
        }

        var response = await inFlight.RunAsync(
            cacheKey,
            token => client.GetAsync(uri, token),
            cancellationToken).ConfigureAwait(false);

        if (response.IsSuccess)
        {
            var parsed = parse(response.Value, now);
            if (parsed.IsSuccess)
            {
                await cache.SaveAsync(cacheKey, new CachedResponse(response.Value, now), cancellationToken).ConfigureAwait(false);
                return Result.Ok(new FetchOutcome<T>(parsed.Value, now, IsStale: false, StaleReason: null));
            }

            return Fallback(cached, parse, parsed.Error);
        }

        return Fallback(cached, parse, response.Error);
    }

    private async Task<CachedResponse?> ReadCacheAsync(string key, CancellationToken cancellationToken)
    {
        var result = await cache.GetAsync(key, cancellationToken).ConfigureAwait(false);
        return result.IsSuccess ? result.Value : null;
    }

    private static Result<FetchOutcome<T>> Fallback<T>(
        CachedResponse? cached,
        Func<string, DateTimeOffset, Result<T>> parse,
        DomainError error)
    {
        if (cached is not null)
        {
            var stale = parse(cached.Body, cached.FetchedAt);
            if (stale.IsSuccess)
            {
                return Result.Ok(new FetchOutcome<T>(stale.Value, cached.FetchedAt, IsStale: true, StaleReason: error));
            }
        }

        return Result.Fail<FetchOutcome<T>>(error);
    }
}
