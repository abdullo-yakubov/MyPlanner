using MyPlanner.Application.Prayer;
using MyPlanner.Application.Records;
using MyPlanner.Application.Weather;
using MyPlanner.Domain.Common;
using MyPlanner.Domain.Prayer;
using MyPlanner.Domain.Weather;
using MyPlanner.Domain.Worship;

namespace MyPlanner.Application.Integration;

/// <summary>Расписание одного дня: расчётные времена API и итоговые с учётом поправок и ручных правок.</summary>
public sealed record PrayerDaySchedule(PrayerDay Calculated, IReadOnlyList<ScheduledPrayer> Timeline);

/// <summary>Погода и намаз для выбранного пользователем города.</summary>
public sealed class ConnectedService(RecordService records, PrayerService prayers, WeatherService weather)
{
    public async Task<Result<ConnectedPreferences>> GetPreferencesAsync(CancellationToken cancellationToken)
    {
        var list = await records.ListAsync<ConnectedPreferences>(cancellationToken).ConfigureAwait(false);
        return list.IsSuccess
            ? Result.Ok(list.Value.Count > 0 ? list.Value[0] : new ConnectedPreferences())
            : Result.Fail<ConnectedPreferences>(list.Error);
    }

    public Task<Result> ChangePreferencesAsync(
        Func<ConnectedPreferences, ConnectedPreferences> change,
        CancellationToken cancellationToken) =>
        records.ChangeAsync<ConnectedPreferences>(
            ConnectedPreferences.SingleId,
            current => Result.Ok(change(current)),
            cancellationToken,
            () => new ConnectedPreferences());

    public async Task<Result<FetchOutcome<WeatherForecast>>> GetWeatherAsync(bool forceRefresh, CancellationToken cancellationToken)
    {
        var preferences = await GetPreferencesAsync(cancellationToken).ConfigureAwait(false);
        return preferences.IsFailure
            ? Result.Fail<FetchOutcome<WeatherForecast>>(preferences.Error)
            : await weather.GetForecastAsync(preferences.Value.City, forceRefresh, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Расписание на месяц. Ручные времена берутся из базы и имеют приоритет над ответом API.</summary>
    public async Task<Result<FetchOutcome<IReadOnlyList<PrayerDaySchedule>>>> GetPrayerMonthAsync(
        int year,
        int month,
        bool forceRefresh,
        CancellationToken cancellationToken)
    {
        var preferences = await GetPreferencesAsync(cancellationToken).ConfigureAwait(false);
        if (preferences.IsFailure)
        {
            return Fail(preferences.Error);
        }

        var overrides = await records.ListAsync<PrayerOverride>(cancellationToken).ConfigureAwait(false);
        if (overrides.IsFailure)
        {
            // Без ручных правок расписание было бы неверным, поэтому не показываем его вовсе.
            return Fail(overrides.Error);
        }

        var settings = preferences.Value.ToSettings();
        var fetched = await prayers
            .GetMonthAsync(preferences.Value.City.Location, year, month, settings, forceRefresh, cancellationToken)
            .ConfigureAwait(false);
        if (fetched.IsFailure)
        {
            return Fail(fetched.Error);
        }

        var manual = overrides.Value.ToDictionary(o => o.Date, o => o.Times);
        var empty = new Dictionary<PrayerName, TimeOnly>();
        IReadOnlyList<PrayerDaySchedule> days = fetched.Value.Value
            .Select(day => new PrayerDaySchedule(
                day,
                PrayerTimeline.BuildDay(day.Date, day.Times, settings, manual.GetValueOrDefault(day.Date) ?? empty)))
            .ToArray();

        return Result.Ok(new FetchOutcome<IReadOnlyList<PrayerDaySchedule>>(
            days, fetched.Value.FetchedAt, fetched.Value.IsStale, fetched.Value.StaleReason));
    }

    /// <summary>Расписание подряд идущих дней, в том числе через границу месяца.</summary>
    public async Task<Result<FetchOutcome<IReadOnlyList<PrayerDaySchedule>>>> GetPrayerDaysAsync(
        DateOnly from,
        int count,
        bool forceRefresh,
        CancellationToken cancellationToken)
    {
        var to = from.AddDays(count - 1);
        var first = await GetPrayerMonthAsync(from.Year, from.Month, forceRefresh, cancellationToken).ConfigureAwait(false);
        if (first.IsFailure)
        {
            return first;
        }

        var days = first.Value.Value.ToList();
        var stale = first.Value.IsStale;
        var reason = first.Value.StaleReason;
        if (to.Month != from.Month)
        {
            var second = await GetPrayerMonthAsync(to.Year, to.Month, forceRefresh, cancellationToken).ConfigureAwait(false);
            if (second.IsSuccess)
            {
                days.AddRange(second.Value.Value);
                stale |= second.Value.IsStale;
                reason ??= second.Value.StaleReason;
            }
        }

        IReadOnlyList<PrayerDaySchedule> range = days
            .Where(d => d.Calculated.Date >= from && d.Calculated.Date <= to)
            .ToArray();
        return Result.Ok(new FetchOutcome<IReadOnlyList<PrayerDaySchedule>>(range, first.Value.FetchedAt, stale, reason));
    }

    private static Result<FetchOutcome<IReadOnlyList<PrayerDaySchedule>>> Fail(DomainError error) =>
        Result.Fail<FetchOutcome<IReadOnlyList<PrayerDaySchedule>>>(error);
}
