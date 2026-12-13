using MyPlanner.Application.Integration;
using MyPlanner.Domain.Common;

namespace MyPlanner.UnitTests.Support;

/// <summary>Часы с ручным управлением времени.</summary>
internal sealed class ManualTimeProvider(DateTimeOffset now) : TimeProvider
{
    public DateTimeOffset Now { get; set; } = now;

    public override DateTimeOffset GetUtcNow() => Now;
}

/// <summary>Подставной клиент API: считает вызовы и отдаёт ответ из делегата.</summary>
internal sealed class FakeJsonApiClient(Func<Uri, CancellationToken, Task<Result<string>>> handler) : IJsonApiClient
{
    private int _calls;

    public int Calls => Volatile.Read(ref _calls);

    public Task<Result<string>> GetAsync(Uri uri, CancellationToken cancellationToken)
    {
        Interlocked.Increment(ref _calls);
        return handler(uri, cancellationToken);
    }
}

/// <summary>Кэш ответов в памяти с той же семантикой, что и SQLite-реализация.</summary>
internal sealed class InMemoryApiResponseCache : IApiResponseCache
{
    // Параллельные вызовы CachedApiFetcher сохраняют ответ одновременно.
    private readonly System.Collections.Concurrent.ConcurrentDictionary<string, CachedResponse> _items = new(StringComparer.Ordinal);

    public Task<Result<CachedResponse?>> GetAsync(string key, CancellationToken cancellationToken)
    {
        _items.TryGetValue(key, out var value);
        return Task.FromResult(Result.Ok<CachedResponse?>(value));
    }

    public Task<Result> SaveAsync(string key, CachedResponse response, CancellationToken cancellationToken)
    {
        _items[key] = response;
        return Task.FromResult(Result.Ok());
    }

    public void Seed(string key, CachedResponse response) => _items[key] = response;

    public bool Contains(string key) => _items.ContainsKey(key);
}

/// <summary>Сценарный обработчик HTTP: для каждой попытки возвращает ответ из делегата.</summary>
internal sealed class ScriptedHandler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
{
    private int _attempts;

    public int Attempts => Volatile.Read(ref _attempts);

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        Interlocked.Increment(ref _attempts);
        return Task.FromResult(respond(request));
    }
}

internal sealed class StaticHttpClientFactory(HttpMessageHandler handler) : IHttpClientFactory
{
    public HttpClient CreateClient(string name) => new(handler, disposeHandler: false);
}
