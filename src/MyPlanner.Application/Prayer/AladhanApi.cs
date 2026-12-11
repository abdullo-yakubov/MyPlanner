using System.Globalization;
using System.Text.Json;
using MyPlanner.Application.Integration;
using MyPlanner.Domain.Common;
using MyPlanner.Domain.Location;
using MyPlanner.Domain.Prayer;
using MyPlanner.Domain.Time;

namespace MyPlanner.Application.Prayer;

/// <summary>Запрос и разбор календаря AlAdhan (https://api.aladhan.com/v1/calendar). Контракт проверен фикстурой aladhan-calendar-dushanbe-2026-12.json.</summary>
public static class AladhanApi
{
    public const string SourceName = "AlAdhan";
    public const string Host = "api.aladhan.com";

    private const double CoordinateTolerance = 0.0001;

    public static Uri BuildCalendarUri(GeoLocation location, int year, int month, PrayerSettings settings)
    {
        ArgumentNullException.ThrowIfNull(location);
        ArgumentNullException.ThrowIfNull(settings);

        var query = string.Join(
            "&",
            $"latitude={location.Latitude.ToString("0.####", CultureInfo.InvariantCulture)}",
            $"longitude={location.Longitude.ToString("0.####", CultureInfo.InvariantCulture)}",
            $"method={settings.MethodId}",
            $"school={(int)settings.AsrSchool}",
            $"timezonestring={Uri.EscapeDataString(AppTimeZone.IanaId)}");

        return new Uri($"https://{Host}/v1/calendar/{year:D4}/{month:D2}?{query}", UriKind.Absolute);
    }

    /// <summary>Название школы в ответе AlAdhan (поле meta.school).</summary>
    public static string SchoolName(AsrSchool school) => school switch
    {
        AsrSchool.Hanafi => "HANAFI",
        AsrSchool.Standard => "STANDARD",
        _ => throw new ArgumentOutOfRangeException(nameof(school)),
    };

    public static Result<IReadOnlyList<PrayerDay>> ParseCalendar(
        string json,
        GeoLocation requested,
        int year,
        int month,
        PrayerSettings settings)
    {
        ArgumentNullException.ThrowIfNull(requested);
        ArgumentNullException.ThrowIfNull(settings);

        try
        {
            using var document = JsonDocument.Parse(json);
            var root = document.RootElement;

            if (root.GetProperty("code").GetInt32() != 200 || Str(root.GetProperty("status")) != "OK")
            {
                return Invalid<IReadOnlyList<PrayerDay>>();
            }

            var data = root.GetProperty("data");
            var expectedDays = DateTime.DaysInMonth(year, month);
            if (data.GetArrayLength() != expectedDays)
            {
                return Invalid<IReadOnlyList<PrayerDay>>();
            }

            var days = new List<PrayerDay>(expectedDays);
            for (var i = 0; i < expectedDays; i++)
            {
                var entry = data[i];
                var date = new DateOnly(year, month, i + 1);

                var gregorianDate = Str(entry.GetProperty("date").GetProperty("gregorian").GetProperty("date"));
                if (gregorianDate != date.ToString("dd-MM-yyyy", CultureInfo.InvariantCulture))
                {
                    return Invalid<IReadOnlyList<PrayerDay>>();
                }

                if (!MetaMatches(entry.GetProperty("meta"), requested, settings))
                {
                    return Invalid<IReadOnlyList<PrayerDay>>();
                }

                var timings = entry.GetProperty("timings");
                var times = new Dictionary<PrayerName, TimeOnly>();
                foreach (var name in PrayerNames.DayOrder)
                {
                    times[name] = ParseTime(timings.GetProperty(name.ToString()));
                }

                TimeOnly? imsak = timings.TryGetProperty("Imsak", out var imsakElement) ? ParseTime(imsakElement) : null;
                days.Add(new PrayerDay(date, times, imsak));
            }

            return Result.Ok<IReadOnlyList<PrayerDay>>(days);
        }
        catch (Exception ex) when (ex is JsonException or KeyNotFoundException or InvalidOperationException
                                       or FormatException or ArgumentOutOfRangeException)
        {
            return Invalid<IReadOnlyList<PrayerDay>>();
        }
    }

    private static bool MetaMatches(JsonElement meta, GeoLocation requested, PrayerSettings settings)
    {
        var latitude = meta.GetProperty("latitude").GetDouble();
        var longitude = meta.GetProperty("longitude").GetDouble();

        return Math.Abs(latitude - requested.Latitude) < CoordinateTolerance
            && Math.Abs(longitude - requested.Longitude) < CoordinateTolerance
            && Str(meta.GetProperty("timezone")) == AppTimeZone.IanaId
            && meta.GetProperty("method").GetProperty("id").GetInt32() == settings.MethodId
            && Str(meta.GetProperty("school")) == SchoolName(settings.AsrSchool);
    }

    /// <summary>AlAdhan возвращает время в виде "05:49 (+05)"; суффикс зоны отбрасывается, зона берётся из приложения.</summary>
    private static TimeOnly ParseTime(JsonElement element)
    {
        var raw = Str(element).Split(' ', StringSplitOptions.RemoveEmptyEntries)[0];
        return TimeOnly.ParseExact(raw, "HH:mm", CultureInfo.InvariantCulture);
    }

    private static string Str(JsonElement element) =>
        element.GetString() ?? throw new FormatException("Ожидалась строка.");

    private static Result<T> Invalid<T>() => Result.Fail<T>(ApiErrors.InvalidResponse);
}
