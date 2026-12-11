using MyPlanner.Domain.Common;

namespace MyPlanner.Domain.Location;

/// <summary>Город из встроенного списка. Координаты — ориентировочные центры городов для запроса прогноза и расписания.</summary>
public sealed record City(string Code, string Name, GeoLocation Location);

public static class CityCatalog
{
    public const string DefaultCode = "dushanbe";

    /// <summary>Координаты Душанбе совпадают с координатами, которые возвращает AlAdhan в поле meta (проверено в V0.3.0).</summary>
    public static readonly City Dushanbe = new(DefaultCode, "Душанбе", Coordinates(38.5598, 68.7870));

    public static readonly City Khujand = new("khujand", "Худжанд", Coordinates(40.2833, 69.6167));

    public static readonly City Kulob = new("kulob", "Куляб", Coordinates(37.9167, 69.7833));

    public static IReadOnlyList<City> All { get; } = [Dushanbe, Khujand, Kulob];

    /// <summary>Возвращает город по коду или город по умолчанию, если код неизвестен (защита от повреждённых настроек).</summary>
    public static City FindOrDefault(string? code) =>
        All.FirstOrDefault(c => string.Equals(c.Code, code, StringComparison.Ordinal)) ?? Dushanbe;

    private static GeoLocation Coordinates(double latitude, double longitude) =>
        GeoLocation.Create(latitude, longitude).Value;
}
