using MyPlanner.Domain.Common;

namespace MyPlanner.Application.Integration;

/// <summary>Получает тело ответа внешнего JSON API. Реализация обязана соблюдать таймауты, лимит размера и allowlist хостов.</summary>
public interface IJsonApiClient
{
    Task<Result<string>> GetAsync(Uri uri, CancellationToken cancellationToken);
}

public sealed record CachedResponse(string Body, DateTimeOffset FetchedAt);

/// <summary>Хранилище последнего успешного ответа API (SQLite). Ошибки хранилища не должны ронять приложение.</summary>
public interface IApiResponseCache
{
    Task<Result<CachedResponse?>> GetAsync(string key, CancellationToken cancellationToken);

    Task<Result> SaveAsync(string key, CachedResponse response, CancellationToken cancellationToken);
}
