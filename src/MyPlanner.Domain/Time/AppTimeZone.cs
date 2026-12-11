namespace MyPlanner.Domain.Time;

/// <summary>
/// Часовой пояс приложения по умолчанию: Asia/Dushanbe (UTC+05:00, без перехода на летнее время).
/// Сначала берётся системная база IANA; если зона недоступна на устройстве, используется фиксированное смещение +05:00.
/// </summary>
public static class AppTimeZone
{
    public const string IanaId = "Asia/Dushanbe";

    public static TimeZoneInfo Zone { get; } = Resolve();

    /// <summary>Возвращает смещение зоны для локального времени без создания DateTimeOffset вручную.</summary>
    public static DateTimeOffset ToOffset(DateTime localWallClock) =>
        new(localWallClock, Zone.GetUtcOffset(localWallClock));

    private static TimeZoneInfo Resolve()
    {
        try
        {
            return TimeZoneInfo.FindSystemTimeZoneById(IanaId);
        }
        catch (TimeZoneNotFoundException)
        {
            return TimeZoneInfo.CreateCustomTimeZone("Asia/Dushanbe-fixed", TimeSpan.FromHours(5), "Душанбе", "Душанбе");
        }
        catch (InvalidTimeZoneException)
        {
            return TimeZoneInfo.CreateCustomTimeZone("Asia/Dushanbe-fixed", TimeSpan.FromHours(5), "Душанбе", "Душанбе");
        }
    }
}
