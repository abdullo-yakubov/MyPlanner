using System.Globalization;
using System.Text.Json;
using MyPlanner.Application.Integration;
using MyPlanner.Domain.Common;
using MyPlanner.Domain.Location;
using MyPlanner.Domain.Time;
using MyPlanner.Domain.Weather;

namespace MyPlanner.Application.Weather;

/// <summary>Запрос и разбор ответа Open-Meteo (https://api.open-meteo.com/v1/forecast). Контракт проверен фикстурой open-meteo-dushanbe-forecast.json.</summary>
public static class OpenMeteoApi
{
    public const string SourceName = "Open-Meteo";
    public const string Host = "api.open-meteo.com";
    public const int HourlyHours = 24;
    public const int ForecastDays = 7;

    private const string LocalTimeFormat = "yyyy-MM-dd'T'HH:mm";

    private static readonly string[] HourlySeries =
        ["temperature_2m", "apparent_temperature", "relative_humidity_2m", "precipitation_probability", "weather_code", "is_day"];

    private static readonly string[] DailySeries =
        ["weather_code", "temperature_2m_max", "temperature_2m_min", "sunrise", "sunset", "precipitation_probability_max"];

    public static Uri BuildUri(GeoLocation location)
    {
        ArgumentNullException.ThrowIfNull(location);

        var query = string.Join(
            "&",
            $"latitude={Format(location.Latitude)}",
            $"longitude={Format(location.Longitude)}",
            "current=temperature_2m,relative_humidity_2m,apparent_temperature,is_day,precipitation,weather_code,wind_speed_10m",
            $"hourly={string.Join(",", HourlySeries)}",
            $"daily={string.Join(",", DailySeries)}",
            $"forecast_days={ForecastDays}",
            $"timezone={Uri.EscapeDataString(AppTimeZone.IanaId)}");

        return new Uri($"https://{Host}/v1/forecast?{query}", UriKind.Absolute);
    }

    public static Result<WeatherForecast> Parse(string json, string locationName, DateTimeOffset fetchedAt)
    {
        try
        {
            using var document = JsonDocument.Parse(json);
            var root = document.RootElement;

            if (Str(root.GetProperty("timezone")) != AppTimeZone.IanaId)
            {
                return Result.Fail<WeatherForecast>(ApiErrors.InvalidResponse);
            }

            var offset = TimeSpan.FromSeconds(root.GetProperty("utc_offset_seconds").GetInt32());

            var current = root.GetProperty("current");
            var observedAt = ParseLocal(Str(current.GetProperty("time")), offset);

            var hourly = root.GetProperty("hourly");
            var hourlyTimes = hourly.GetProperty("time");
            var hourlyCount = hourlyTimes.GetArrayLength();
            RequireSeries(hourly, hourlyCount, HourlySeries);

            var currentHour = new DateTimeOffset(observedAt.Year, observedAt.Month, observedAt.Day, observedAt.Hour, 0, 0, offset);
            var start = FindIndex(hourlyTimes, offset, currentHour);
            if (start < 0 || start + HourlyHours > hourlyCount)
            {
                return Result.Fail<WeatherForecast>(ApiErrors.InvalidResponse);
            }

            var hours = new List<HourlyWeather>(HourlyHours);
            for (var i = start; i < start + HourlyHours; i++)
            {
                var description = WmoWeatherCodes.Describe(Int(hourly, "weather_code", i));
                hours.Add(new HourlyWeather(
                    ParseLocal(Str(hourlyTimes[i]), offset),
                    Dbl(hourly, "temperature_2m", i),
                    Dbl(hourly, "apparent_temperature", i),
                    Round(Dbl(hourly, "relative_humidity_2m", i)),
                    NullableRound(hourly, "precipitation_probability", i),
                    description.Condition,
                    Int(hourly, "is_day", i) == 1));
            }

            var currentDescription = WmoWeatherCodes.Describe(current.GetProperty("weather_code").GetInt32());
            var currentWeather = new CurrentWeather(
                observedAt,
                current.GetProperty("temperature_2m").GetDouble(),
                current.GetProperty("apparent_temperature").GetDouble(),
                Round(current.GetProperty("relative_humidity_2m").GetDouble()),
                current.GetProperty("wind_speed_10m").GetDouble(),
                current.GetProperty("precipitation").GetDouble(),
                hours[0].PrecipitationProbabilityPercent,
                currentDescription.Condition,
                currentDescription.Text,
                current.GetProperty("is_day").GetInt32() == 1);

            var daily = root.GetProperty("daily");
            var dailyTimes = daily.GetProperty("time");
            var dailyCount = dailyTimes.GetArrayLength();
            if (dailyCount != ForecastDays)
            {
                return Result.Fail<WeatherForecast>(ApiErrors.InvalidResponse);
            }

            RequireSeries(daily, dailyCount, DailySeries);
            var days = new List<DailyWeather>(dailyCount);
            for (var i = 0; i < dailyCount; i++)
            {
                var description = WmoWeatherCodes.Describe(Int(daily, "weather_code", i));
                days.Add(new DailyWeather(
                    DateOnly.ParseExact(Str(dailyTimes[i]), "yyyy-MM-dd", CultureInfo.InvariantCulture),
                    Dbl(daily, "temperature_2m_min", i),
                    Dbl(daily, "temperature_2m_max", i),
                    NullableRound(daily, "precipitation_probability_max", i),
                    description.Condition,
                    description.Text,
                    ParseLocal(Str(daily.GetProperty("sunrise")[i]), offset),
                    ParseLocal(Str(daily.GetProperty("sunset")[i]), offset)));
            }

            return Result.Ok(new WeatherForecast(locationName, SourceName, fetchedAt, currentWeather, hours, days));
        }
        catch (Exception ex) when (ex is JsonException or KeyNotFoundException or InvalidOperationException
                                       or FormatException or ArgumentOutOfRangeException)
        {
            return Result.Fail<WeatherForecast>(ApiErrors.InvalidResponse);
        }
    }

    private static void RequireSeries(JsonElement obj, int expected, string[] names)
    {
        foreach (var name in names)
        {
            if (obj.GetProperty(name).GetArrayLength() != expected)
            {
                throw new FormatException($"Серия {name} имеет другую длину.");
            }
        }
    }

    private static int FindIndex(JsonElement times, TimeSpan offset, DateTimeOffset target)
    {
        for (var i = 0; i < times.GetArrayLength(); i++)
        {
            if (ParseLocal(Str(times[i]), offset) == target)
            {
                return i;
            }
        }

        return -1;
    }

    private static DateTimeOffset ParseLocal(string value, TimeSpan offset)
    {
        var local = DateTime.ParseExact(value, LocalTimeFormat, CultureInfo.InvariantCulture, DateTimeStyles.None);
        return new DateTimeOffset(local, offset);
    }

    private static string Str(JsonElement element) =>
        element.GetString() ?? throw new FormatException("Ожидалась строка.");

    private static double Dbl(JsonElement obj, string name, int index) => obj.GetProperty(name)[index].GetDouble();

    private static int Int(JsonElement obj, string name, int index) => obj.GetProperty(name)[index].GetInt32();

    private static int? NullableRound(JsonElement obj, string name, int index)
    {
        var element = obj.GetProperty(name)[index];
        return element.ValueKind == JsonValueKind.Null ? null : Round(element.GetDouble());
    }

    private static int Round(double value) => (int)Math.Round(value, MidpointRounding.AwayFromZero);

    private static string Format(double value) => value.ToString("0.####", CultureInfo.InvariantCulture);
}
