using Xunit;
using MyPlanner.Application.Integration;
using MyPlanner.Domain.Common;
using MyPlanner.UnitTests.Support;

namespace MyPlanner.UnitTests.Integration;

public sealed class CachedApiFetcherTests
{
    private const string Key = "weather:test";
    private static readonly Uri Endpoint = new("https://api.open-meteo.com/v1/forecast?x=1");
    private static readonly DateTimeOffset Now = new(2026, 12, 11, 10, 0, 0, TimeSpan.Zero);
    private static readonly TimeSpan Ttl = TimeSpan.FromMinutes(30);

    private static Result<string> ParseBody(string body, DateTimeOffset fetchedAt) =>
        body == "bad" ? Result.Fail<string>(ApiErrors.InvalidResponse) : Result.Ok(body);

    private static (CachedApiFetcher Fetcher, FakeJsonApiClient Client, InMemoryApiResponseCache Cache) Create(
        Func<Uri, CancellationToken, Task<Result<string>>> handler,
        ManualTimeProvider time)
    {
        var client = new FakeJsonApiClient(handler);
        var cache = new InMemoryApiResponseCache();
        return (new CachedApiFetcher(client, cache, new InFlightRequests(), time), client, cache);
    }

    [Fact]
    public async Task Fresh_cache_is_returned_without_network_call()
    {
        var time = new ManualTimeProvider(Now);
        var (fetcher, client, cache) = Create((_, _) => Task.FromResult(Result.Ok("network")), time);
        cache.Seed(Key, new CachedResponse("cached", Now - TimeSpan.FromMinutes(5)));

        var result = await fetcher.GetAsync(Key, Endpoint, Ttl, ParseBody, CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Equal("cached", result.Value.Value);
        Assert.False(result.Value.IsStale);
        Assert.Equal(0, client.Calls);
    }

    [Fact]
    public async Task Expired_cache_triggers_fetch_and_saves_new_body()
    {
        var time = new ManualTimeProvider(Now);
        var (fetcher, client, cache) = Create((_, _) => Task.FromResult(Result.Ok("fresh")), time);
        cache.Seed(Key, new CachedResponse("old", Now - TimeSpan.FromHours(1)));

        var result = await fetcher.GetAsync(Key, Endpoint, Ttl, ParseBody, CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Equal("fresh", result.Value.Value);
        Assert.False(result.Value.IsStale);
        Assert.Equal(1, client.Calls);
        var saved = await cache.GetAsync(Key, CancellationToken.None);
        Assert.Equal("fresh", saved.Value!.Body);
        Assert.Equal(Now, saved.Value.FetchedAt);
    }

    [Fact]
    public async Task Network_failure_with_saved_response_returns_stale_outcome()
    {
        var time = new ManualTimeProvider(Now);
        var (fetcher, _, cache) = Create((_, _) => Task.FromResult(Result.Fail<string>(ApiErrors.Unreachable)), time);
        var savedAt = Now - TimeSpan.FromHours(2);
        cache.Seed(Key, new CachedResponse("cached", savedAt));

        var result = await fetcher.GetAsync(Key, Endpoint, Ttl, ParseBody, CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Equal("cached", result.Value.Value);
        Assert.True(result.Value.IsStale);
        Assert.Equal(ApiErrors.Unreachable, result.Value.StaleReason);
        Assert.Equal(savedAt, result.Value.FetchedAt);
    }

    [Fact]
    public async Task Network_failure_without_saved_response_fails()
    {
        var time = new ManualTimeProvider(Now);
        var (fetcher, _, _) = Create((_, _) => Task.FromResult(Result.Fail<string>(ApiErrors.Unreachable)), time);

        var result = await fetcher.GetAsync(Key, Endpoint, Ttl, ParseBody, CancellationToken.None);

        Assert.True(result.IsFailure);
        Assert.Equal(ApiErrors.Unreachable, result.Error);
    }

    [Fact]
    public async Task Unparseable_network_body_keeps_previous_cache_and_reports_stale()
    {
        var time = new ManualTimeProvider(Now);
        var (fetcher, _, cache) = Create((_, _) => Task.FromResult(Result.Ok("bad")), time);
        cache.Seed(Key, new CachedResponse("good", Now - TimeSpan.FromHours(1)));

        var result = await fetcher.GetAsync(Key, Endpoint, Ttl, ParseBody, CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Equal("good", result.Value.Value);
        Assert.True(result.Value.IsStale);
        Assert.Equal(ApiErrors.InvalidResponse, result.Value.StaleReason);
        var stored = await cache.GetAsync(Key, CancellationToken.None);
        Assert.Equal("good", stored.Value!.Body);
    }

    [Fact]
    public async Task Concurrent_requests_for_same_key_share_one_network_call()
    {
        var time = new ManualTimeProvider(Now);
        var gate = new TaskCompletionSource<Result<string>>(TaskCreationOptions.RunContinuationsAsynchronously);
        var (fetcher, client, _) = Create((_, _) => gate.Task, time);

        var calls = Enumerable.Range(0, 5)
            .Select(_ => fetcher.GetAsync(Key, Endpoint, Ttl, ParseBody, CancellationToken.None))
            .ToArray();

        // Все вызовы должны успеть присоединиться к уже выполняющемуся запросу до его завершения.
        await Task.Delay(100);
        gate.SetResult(Result.Ok("shared"));
        var results = await Task.WhenAll(calls);

        Assert.Equal(1, client.Calls);
        Assert.All(results, r => Assert.Equal("shared", r.Value.Value));
    }
}
