using Xunit;
using MyPlanner.Application.Integration;
using MyPlanner.Application.Weather;
using MyPlanner.Domain.Location;
using MyPlanner.Domain.Weather;
using MyPlanner.UnitTests.Support;

namespace MyPlanner.UnitTests.Weather;

public sealed class OpenMeteoApiTests
{
    private static readonly DateTimeOffset FetchedAt = new(2026, 12, 11, 10, 46, 0, TimeSpan.Zero);
    private static readonly TimeSpan DushanbeOffset = TimeSpan.FromHours(5);

    [Fact]
    public void BuildUri_targets_https_host_with_dushanbe_timezone()
    {
        var location = GeoLocation.Create(38.5598, 68.787).Value;

        var uri = OpenMeteoApi.BuildUri(location);

        Assert.Equal("https", uri.Scheme);
        Assert.Equal(OpenMeteoApi.Host, uri.Host);
        Assert.Contains("latitude=38.5598", uri.Query, StringComparison.Ordinal);
        Assert.Contains("timezone=Asia%2FDushanbe", uri.Query, StringComparison.Ordinal);
    }

    [Fact]
    public void Parse_fixture_maps_current_conditions()
    {
        var result = OpenMeteoApi.Parse(TestFixtures.Read("open-meteo-dushanbe-forecast.json"), "Душанбе", FetchedAt);

        Assert.True(result.IsSuccess);
        var current = result.Value.Current;
        Assert.Equal(new DateTimeOffset(2026, 12, 11, 15, 45, 0, DushanbeOffset), current.ObservedAt);
        Assert.Equal(6.2, current.TemperatureC, precision: 1);
        Assert.Equal(WeatherCondition.Clear, current.Condition);
        Assert.True(current.IsDay);
        Assert.Equal(OpenMeteoApi.SourceName, result.Value.SourceName);
        Assert.Equal(FetchedAt, result.Value.FetchedAt);
    }

    [Fact]
    public void Parse_fixture_returns_24_hours_starting_at_current_hour()
    {
        var result = OpenMeteoApi.Parse(TestFixtures.Read("open-meteo-dushanbe-forecast.json"), "Душанбе", FetchedAt);

        Assert.True(result.IsSuccess);
        Assert.Equal(OpenMeteoApi.HourlyHours, result.Value.Hourly.Count);
        Assert.Equal(new DateTimeOffset(2026, 12, 11, 15, 0, 0, DushanbeOffset), result.Value.Hourly[0].Time);
    }

    [Fact]
    public void Parse_fixture_returns_seven_days_with_sun_times()
    {
        var result = OpenMeteoApi.Parse(TestFixtures.Read("open-meteo-dushanbe-forecast.json"), "Душанбе", FetchedAt);

        Assert.True(result.IsSuccess);
        Assert.Equal(OpenMeteoApi.ForecastDays, result.Value.Daily.Count);
        var today = result.Value.Daily[0];
        Assert.Equal(new DateOnly(2026, 12, 11), today.Date);
        Assert.True(today.Sunrise < today.Sunset);
        Assert.Equal(WmoWeatherCodes.Describe(86).Condition, today.Condition);
    }

    [Fact]
    public void Parse_rejects_response_in_another_timezone()
    {
        var json = TestFixtures.Read("open-meteo-dushanbe-forecast.json").Replace(
            "Asia/Dushanbe", "Europe/Berlin", StringComparison.Ordinal);

        var result = OpenMeteoApi.Parse(json, "Душанбе", FetchedAt);

        Assert.True(result.IsFailure);
        Assert.Equal(ApiErrors.InvalidResponse, result.Error);
    }

    [Fact]
    public void Parse_rejects_malformed_json()
    {
        var result = OpenMeteoApi.Parse("{ not json", "Душанбе", FetchedAt);

        Assert.True(result.IsFailure);
        Assert.Equal(ApiErrors.InvalidResponse, result.Error);
    }
}
