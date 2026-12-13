using MyPlanner.Application.Integration;
using MyPlanner.Domain.Common;
using MyPlanner.Domain.Location;
using MyPlanner.Domain.Weather;

namespace MyPlanner.Application.Weather;

public sealed class WeatherService(CachedApiFetcher fetcher)
{
    public static readonly TimeSpan CacheTtl = TimeSpan.FromMinutes(30);

    public Task<Result<FetchOutcome<WeatherForecast>>> GetForecastAsync(City city, CancellationToken cancellationToken) =>
        GetForecastAsync(city, forceRefresh: false, cancellationToken);

    /// <summary>Ручное обновление (<paramref name="forceRefresh"/>) всегда идёт в сеть, а при ошибке показывает кэш.</summary>
    public Task<Result<FetchOutcome<WeatherForecast>>> GetForecastAsync(
        City city,
        bool forceRefresh,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(city);

        return fetcher.GetAsync(
            cacheKey: $"weather:{OpenMeteoApi.SourceName}:{city.Code}",
            uri: OpenMeteoApi.BuildUri(city.Location),
            ttl: forceRefresh ? TimeSpan.Zero : CacheTtl,
            parse: (body, fetchedAt) => OpenMeteoApi.Parse(body, city.Name, fetchedAt),
            cancellationToken: cancellationToken);
    }
}
