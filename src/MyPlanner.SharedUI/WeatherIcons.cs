using MyPlanner.Domain.Weather;

namespace MyPlanner.SharedUI;

/// <summary>Значки погоды. Системные эмодзи работают без сети и без графических ресурсов.</summary>
public static class WeatherIcons
{
    public static string For(WeatherCondition condition, bool isDay) => WmoWeatherCodes.IconKey(condition, isDay) switch
    {
        "clear-day" => "☀️",
        "clear-night" => "🌙",
        "partly-cloudy-day" => "⛅",
        "partly-cloudy-night" => "☁️",
        "overcast" => "☁️",
        "fog" => "🌫️",
        "drizzle" => "🌦️",
        "rain" => "🌧️",
        "freezing-rain" => "🌧️",
        "snow" => "❄️",
        "showers" => "🌦️",
        "snow-showers" => "🌨️",
        "thunderstorm" => "⛈️",
        _ => "❔",
    };
}
