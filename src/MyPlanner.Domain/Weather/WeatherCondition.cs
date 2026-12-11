namespace MyPlanner.Domain.Weather;

/// <summary>Категория погоды, сгруппированная из кодов WMO Weather interpretation codes.</summary>
public enum WeatherCondition
{
    Unknown = 0,
    Clear = 1,
    PartlyCloudy = 2,
    Overcast = 3,
    Fog = 4,
    Drizzle = 5,
    Rain = 6,
    FreezingRain = 7,
    Snow = 8,
    Showers = 9,
    SnowShowers = 10,
    Thunderstorm = 11,
}

/// <summary>Описание кода WMO. Неизвестный код не заменяется догадкой: возвращается <see cref="WeatherCondition.Unknown"/>.</summary>
public readonly record struct WeatherDescription(WeatherCondition Condition, string Text);

/// <summary>Таблица кодов WMO из документации Open-Meteo (weather_code).</summary>
public static class WmoWeatherCodes
{
    private static readonly Dictionary<int, WeatherDescription> Table = new()
    {
        [0] = new(WeatherCondition.Clear, "Ясно"),
        [1] = new(WeatherCondition.Clear, "Преимущественно ясно"),
        [2] = new(WeatherCondition.PartlyCloudy, "Переменная облачность"),
        [3] = new(WeatherCondition.Overcast, "Пасмурно"),
        [45] = new(WeatherCondition.Fog, "Туман"),
        [48] = new(WeatherCondition.Fog, "Изморозевый туман"),
        [51] = new(WeatherCondition.Drizzle, "Слабая морось"),
        [53] = new(WeatherCondition.Drizzle, "Морось"),
        [55] = new(WeatherCondition.Drizzle, "Сильная морось"),
        [56] = new(WeatherCondition.FreezingRain, "Слабая ледяная морось"),
        [57] = new(WeatherCondition.FreezingRain, "Сильная ледяная морось"),
        [61] = new(WeatherCondition.Rain, "Слабый дождь"),
        [63] = new(WeatherCondition.Rain, "Дождь"),
        [65] = new(WeatherCondition.Rain, "Сильный дождь"),
        [66] = new(WeatherCondition.FreezingRain, "Слабый ледяной дождь"),
        [67] = new(WeatherCondition.FreezingRain, "Сильный ледяной дождь"),
        [71] = new(WeatherCondition.Snow, "Слабый снег"),
        [73] = new(WeatherCondition.Snow, "Снег"),
        [75] = new(WeatherCondition.Snow, "Сильный снег"),
        [77] = new(WeatherCondition.Snow, "Снежные зёрна"),
        [80] = new(WeatherCondition.Showers, "Слабые ливни"),
        [81] = new(WeatherCondition.Showers, "Ливни"),
        [82] = new(WeatherCondition.Showers, "Сильные ливни"),
        [85] = new(WeatherCondition.SnowShowers, "Слабый снегопад"),
        [86] = new(WeatherCondition.SnowShowers, "Сильный снегопад"),
        [95] = new(WeatherCondition.Thunderstorm, "Гроза"),
        [96] = new(WeatherCondition.Thunderstorm, "Гроза с небольшим градом"),
        [99] = new(WeatherCondition.Thunderstorm, "Гроза с сильным градом"),
    };

    public static WeatherDescription Describe(int code) =>
        Table.TryGetValue(code, out var description)
            ? description
            : new WeatherDescription(WeatherCondition.Unknown, "Нет данных о погоде");

    /// <summary>Ключ иконки для дизайн-системы. Дневные и ночные варианты различаются только для ясно и переменной облачности.</summary>
    public static string IconKey(WeatherCondition condition, bool isDay) => condition switch
    {
        WeatherCondition.Clear => isDay ? "clear-day" : "clear-night",
        WeatherCondition.PartlyCloudy => isDay ? "partly-cloudy-day" : "partly-cloudy-night",
        WeatherCondition.Overcast => "overcast",
        WeatherCondition.Fog => "fog",
        WeatherCondition.Drizzle => "drizzle",
        WeatherCondition.Rain => "rain",
        WeatherCondition.FreezingRain => "freezing-rain",
        WeatherCondition.Snow => "snow",
        WeatherCondition.Showers => "showers",
        WeatherCondition.SnowShowers => "snow-showers",
        WeatherCondition.Thunderstorm => "thunderstorm",
        _ => "unknown",
    };
}
