namespace MyPlanner.Domain.Prayer;

/// <summary>Времена суток. <see cref="Sunrise"/> не является намазом и не участвует в расчёте следующего намаза.</summary>
public enum PrayerName
{
    Fajr = 0,
    Sunrise = 1,
    Dhuhr = 2,
    Asr = 3,
    Maghrib = 4,
    Isha = 5,
}

public static class PrayerNames
{
    /// <summary>Пять обязательных намазов в порядке суток.</summary>
    public static IReadOnlyList<PrayerName> Obligatory { get; } =
        [PrayerName.Fajr, PrayerName.Dhuhr, PrayerName.Asr, PrayerName.Maghrib, PrayerName.Isha];

    /// <summary>Все времена дня в порядке суток.</summary>
    public static IReadOnlyList<PrayerName> DayOrder { get; } =
        [PrayerName.Fajr, PrayerName.Sunrise, PrayerName.Dhuhr, PrayerName.Asr, PrayerName.Maghrib, PrayerName.Isha];

    public static string DisplayName(PrayerName name) => name switch
    {
        PrayerName.Fajr => "Бомдод (Фаджр)",
        PrayerName.Sunrise => "Восход",
        PrayerName.Dhuhr => "Пешин (Зухр)",
        PrayerName.Asr => "Аср",
        PrayerName.Maghrib => "Шом (Магриб)",
        PrayerName.Isha => "Хуфтан (Иша)",
        _ => name.ToString(),
    };
}
