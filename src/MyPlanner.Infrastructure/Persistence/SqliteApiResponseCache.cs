using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using MyPlanner.Application.Integration;
using MyPlanner.Domain.Common;

namespace MyPlanner.Infrastructure.Persistence;

/// <summary>Кэш последнего успешного ответа API в SQLite. Ошибки доступа возвращаются как <see cref="Result"/>.</summary>
public sealed class SqliteApiResponseCache(IDbContextFactory<AppDbContext> contextFactory) : IApiResponseCache
{
    private static readonly DomainError StorageFailed = new("storage.failed", "Не удалось прочитать локальное хранилище.");

    public async Task<Result<CachedResponse?>> GetAsync(string key, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrEmpty(key);

        try
        {
            await using var context = await contextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
            var row = await context.ApiCache
                .AsNoTracking()
                .SingleOrDefaultAsync(x => x.CacheKey == key, cancellationToken)
                .ConfigureAwait(false);

            return Result.Ok<CachedResponse?>(row is null ? null : new CachedResponse(row.Body, row.FetchedAtUtc));
        }
        catch (Exception ex) when (ex is DbException or InvalidOperationException)
        {
            return Result.Fail<CachedResponse?>(StorageFailed);
        }
    }

    public async Task<Result> SaveAsync(string key, CachedResponse response, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrEmpty(key);
        ArgumentNullException.ThrowIfNull(response);

        try
        {
            // Один атомарный upsert: «прочитать, затем вставить» ломалось на UNIQUE,
            // когда два экрана одновременно кэшировали один и тот же ответ.
            await using var context = await contextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
            await context.Database.ExecuteSqlInterpolatedAsync(
                $"""
                INSERT INTO api_cache (cache_key, body, fetched_at_utc) VALUES ({key}, {response.Body}, {response.FetchedAt})
                ON CONFLICT(cache_key) DO UPDATE SET body = excluded.body, fetched_at_utc = excluded.fetched_at_utc;
                """,
                cancellationToken).ConfigureAwait(false);
            return Result.Ok();
        }
        catch (Exception ex) when (ex is DbException or DbUpdateException or InvalidOperationException)
        {
            return Result.Fail(StorageFailed);
        }
    }
}
