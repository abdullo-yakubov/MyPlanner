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
            await using var context = await contextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
            var row = await context.ApiCache
                .SingleOrDefaultAsync(x => x.CacheKey == key, cancellationToken)
                .ConfigureAwait(false);

            if (row is null)
            {
                context.ApiCache.Add(new ApiCacheRow
                {
                    CacheKey = key,
                    Body = response.Body,
                    FetchedAtUtc = response.FetchedAt,
                });
            }
            else
            {
                row.Body = response.Body;
                row.FetchedAtUtc = response.FetchedAt;
            }

            await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            return Result.Ok();
        }
        catch (Exception ex) when (ex is DbException or InvalidOperationException)
        {
            return Result.Fail(StorageFailed);
        }
    }
}
