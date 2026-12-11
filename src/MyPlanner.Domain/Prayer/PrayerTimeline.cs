using MyPlanner.Domain.Time;

namespace MyPlanner.Domain.Prayer;

/// <summary>Итоговое время намаза с признаком происхождения.</summary>
public sealed record ScheduledPrayer(
    PrayerName Name,
    DateOnly Date,
    DateTimeOffset At,
    bool IsManual,
    int OffsetMinutes);

public static class PrayerTimeline
{
    /// <summary>
    /// Строит времена одного дня: сначала ручное время (если задано), иначе время API плюс поправка.
    /// Поправка применяется к точному моменту, поэтому 23:59 + 2 мин корректно даёт следующий день 00:01.
    /// </summary>
    public static IReadOnlyList<ScheduledPrayer> BuildDay(
        DateOnly date,
        IReadOnlyDictionary<PrayerName, TimeOnly> apiTimes,
        PrayerSettings settings,
        IReadOnlyDictionary<PrayerName, TimeOnly> manualTimes)
    {
        ArgumentNullException.ThrowIfNull(apiTimes);
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(manualTimes);

        var result = new List<ScheduledPrayer>(PrayerNames.DayOrder.Count);
        foreach (var name in PrayerNames.DayOrder)
        {
            if (!apiTimes.TryGetValue(name, out var apiTime))
            {
                throw new ArgumentException($"Нет времени API для {name}.", nameof(apiTimes));
            }

            if (manualTimes.TryGetValue(name, out var manual))
            {
                result.Add(new ScheduledPrayer(name, date, AppTimeZone.ToOffset(date.ToDateTime(manual)), IsManual: true, OffsetMinutes: 0));
                continue;
            }

            var offset = settings.OffsetMinutes.GetValueOrDefault(name);
            var at = AppTimeZone.ToOffset(date.ToDateTime(apiTime)).AddMinutes(offset);
            result.Add(new ScheduledPrayer(name, date, at, IsManual: false, OffsetMinutes: offset));
        }

        return result;
    }

    /// <summary>Ближайший обязательный намаз строго после <paramref name="now"/>. Возвращает null, если в переданном окне его нет.</summary>
    public static ScheduledPrayer? FindNext(DateTimeOffset now, IEnumerable<ScheduledPrayer> timeline)
    {
        ArgumentNullException.ThrowIfNull(timeline);

        return timeline
            .Where(p => p.At > now && PrayerNames.Obligatory.Contains(p.Name))
            .OrderBy(p => p.At)
            .FirstOrDefault();
    }
}
