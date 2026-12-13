using MyPlanner.Application.Integration;
using MyPlanner.Domain.Common;
using MyPlanner.Domain.Location;
using MyPlanner.Domain.Prayer;

namespace MyPlanner.Application.Prayer;

public sealed class PrayerService(CachedApiFetcher fetcher)
{
    /// <summary>Календарь месяца меняется редко; ключ кэша включает координаты, метод и школу, поэтому смена настроек даёт новый запрос.</summary>
    public static readonly TimeSpan CalendarCacheTtl = TimeSpan.FromDays(30);

    public Task<Result<FetchOutcome<IReadOnlyList<PrayerDay>>>> GetMonthAsync(
        GeoLocation location,
        int year,
        int month,
        PrayerSettings settings,
        CancellationToken cancellationToken) =>
        GetMonthAsync(location, year, month, settings, forceRefresh: false, cancellationToken);

    public Task<Result<FetchOutcome<IReadOnlyList<PrayerDay>>>> GetMonthAsync(
        GeoLocation location,
        int year,
        int month,
        PrayerSettings settings,
        bool forceRefresh,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(location);
        ArgumentNullException.ThrowIfNull(settings);

        var key = FormattableString.Invariant(
            $"prayer:{AladhanApi.SourceName}:{location.Latitude:0.####}:{location.Longitude:0.####}:{settings.MethodId}:{(int)settings.AsrSchool}:{year:D4}-{month:D2}");

        return fetcher.GetAsync(
            cacheKey: key,
            uri: AladhanApi.BuildCalendarUri(location, year, month, settings),
            ttl: forceRefresh ? TimeSpan.Zero : CalendarCacheTtl,
            parse: (body, _) => AladhanApi.ParseCalendar(body, location, year, month, settings),
            cancellationToken: cancellationToken);
    }

    /// <summary>
    /// Итоговое расписание дня: API-время + поправки, ручные времена имеют приоритет.
    /// Ручные времена передаются вызывающим кодом из хранилища пользователя и не перезаписываются обновлением кэша.
    /// </summary>
    public async Task<Result<FetchOutcome<IReadOnlyList<ScheduledPrayer>>>> GetTimelineAsync(
        GeoLocation location,
        DateOnly date,
        PrayerSettings settings,
        IReadOnlyDictionary<PrayerName, TimeOnly> manualTimes,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(manualTimes);

        var month = await GetMonthAsync(location, date.Year, date.Month, settings, cancellationToken).ConfigureAwait(false);
        if (month.IsFailure)
        {
            return Result.Fail<FetchOutcome<IReadOnlyList<ScheduledPrayer>>>(month.Error);
        }

        var day = month.Value.Value.FirstOrDefault(d => d.Date == date);
        if (day is null)
        {
            return Result.Fail<FetchOutcome<IReadOnlyList<ScheduledPrayer>>>(ApiErrors.InvalidResponse);
        }

        var timeline = PrayerTimeline.BuildDay(date, day.Times, settings, manualTimes);
        return Result.Ok(new FetchOutcome<IReadOnlyList<ScheduledPrayer>>(
            timeline,
            month.Value.FetchedAt,
            month.Value.IsStale,
            month.Value.StaleReason));
    }
}
