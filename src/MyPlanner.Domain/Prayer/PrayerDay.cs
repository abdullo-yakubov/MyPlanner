namespace MyPlanner.Domain.Prayer;

/// <summary>Времена одного дня, полученные от API расчёта (без поправок пользователя). Imsak задаётся отдельно и не участвует в списке намазов.</summary>
public sealed record PrayerDay(
    DateOnly Date,
    IReadOnlyDictionary<PrayerName, TimeOnly> Times,
    TimeOnly? Imsak);
