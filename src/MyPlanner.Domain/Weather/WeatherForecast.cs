namespace MyPlanner.Domain.Weather;

/// <summary>Текущие условия. Вероятность осадков — оценка модели на ближайший час, а не гарантия события.</summary>
public sealed record CurrentWeather(
    DateTimeOffset ObservedAt,
    double TemperatureC,
    double ApparentTemperatureC,
    int HumidityPercent,
    double WindSpeedKmh,
    double PrecipitationMm,
    int? PrecipitationProbabilityPercent,
    WeatherCondition Condition,
    string ConditionText,
    bool IsDay);

public sealed record HourlyWeather(
    DateTimeOffset Time,
    double TemperatureC,
    double ApparentTemperatureC,
    int HumidityPercent,
    int? PrecipitationProbabilityPercent,
    WeatherCondition Condition,
    bool IsDay);

/// <summary>Дневной прогноз. Иконка дневная: модель не даёт отдельного ночного кода для суточной сводки.</summary>
public sealed record DailyWeather(
    DateOnly Date,
    double MinTemperatureC,
    double MaxTemperatureC,
    int? PrecipitationProbabilityMaxPercent,
    WeatherCondition Condition,
    string ConditionText,
    DateTimeOffset Sunrise,
    DateTimeOffset Sunset);

/// <summary>Полный прогноз для одной точки. <see cref="FetchedAt"/> — момент получения данных из API, а не момент отображения.</summary>
public sealed record WeatherForecast(
    string LocationName,
    string SourceName,
    DateTimeOffset FetchedAt,
    CurrentWeather Current,
    IReadOnlyList<HourlyWeather> Hourly,
    IReadOnlyList<DailyWeather> Daily);
