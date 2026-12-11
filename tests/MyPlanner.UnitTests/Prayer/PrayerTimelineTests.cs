using Xunit;
using MyPlanner.Domain.Prayer;

namespace MyPlanner.UnitTests.Prayer;

public sealed class PrayerTimelineTests
{
    private static readonly DateOnly Date = new(2026, 12, 11);
    private static readonly TimeSpan DushanbeOffset = TimeSpan.FromHours(5);

    private static Dictionary<PrayerName, TimeOnly> ApiTimes() => new()
    {
        [PrayerName.Fajr] = new TimeOnly(5, 49),
        [PrayerName.Sunrise] = new TimeOnly(7, 23),
        [PrayerName.Dhuhr] = new TimeOnly(12, 14),
        [PrayerName.Asr] = new TimeOnly(15, 25),
        [PrayerName.Maghrib] = new TimeOnly(17, 4),
        [PrayerName.Isha] = new TimeOnly(18, 33),
    };

    private static ScheduledPrayer Find(IEnumerable<ScheduledPrayer> timeline, PrayerName name) =>
        timeline.Single(p => p.Name == name);

    [Fact]
    public void Manual_time_overrides_api_time()
    {
        var manual = new Dictionary<PrayerName, TimeOnly> { [PrayerName.Fajr] = new TimeOnly(6, 0) };

        var timeline = PrayerTimeline.BuildDay(Date, ApiTimes(), PrayerSettings.Default, manual);

        var fajr = Find(timeline, PrayerName.Fajr);
        Assert.True(fajr.IsManual);
        Assert.Equal(new DateTimeOffset(2026, 12, 11, 6, 0, 0, DushanbeOffset), fajr.At);
    }

    [Fact]
    public void Offset_is_applied_to_api_time_and_marked_as_not_manual()
    {
        var settings = PrayerSettings.Create(3, AsrSchool.Hanafi, new Dictionary<PrayerName, int> { [PrayerName.Dhuhr] = 5 }).Value;

        var timeline = PrayerTimeline.BuildDay(Date, ApiTimes(), settings, new Dictionary<PrayerName, TimeOnly>());

        var dhuhr = Find(timeline, PrayerName.Dhuhr);
        Assert.False(dhuhr.IsManual);
        Assert.Equal(5, dhuhr.OffsetMinutes);
        Assert.Equal(new DateTimeOffset(2026, 12, 11, 12, 19, 0, DushanbeOffset), dhuhr.At);
    }

    [Fact]
    public void Offset_crossing_midnight_moves_to_next_day()
    {
        var apiTimes = ApiTimes();
        apiTimes[PrayerName.Isha] = new TimeOnly(23, 59);
        var settings = PrayerSettings.Create(3, AsrSchool.Hanafi, new Dictionary<PrayerName, int> { [PrayerName.Isha] = 2 }).Value;

        var timeline = PrayerTimeline.BuildDay(Date, apiTimes, settings, new Dictionary<PrayerName, TimeOnly>());

        var isha = Find(timeline, PrayerName.Isha);
        Assert.Equal(new DateTimeOffset(2026, 12, 12, 0, 1, 0, DushanbeOffset), isha.At);
    }

    [Fact]
    public void FindNext_skips_sunrise_because_it_is_not_obligatory()
    {
        var timeline = PrayerTimeline.BuildDay(Date, ApiTimes(), PrayerSettings.Default, new Dictionary<PrayerName, TimeOnly>());
        var now = new DateTimeOffset(2026, 12, 11, 7, 0, 0, DushanbeOffset);

        var next = PrayerTimeline.FindNext(now, timeline);

        Assert.NotNull(next);
        Assert.Equal(PrayerName.Dhuhr, next.Name);
    }

    [Fact]
    public void FindNext_returns_null_after_last_obligatory_prayer()
    {
        var timeline = PrayerTimeline.BuildDay(Date, ApiTimes(), PrayerSettings.Default, new Dictionary<PrayerName, TimeOnly>());
        var now = new DateTimeOffset(2026, 12, 11, 19, 0, 0, DushanbeOffset);

        Assert.Null(PrayerTimeline.FindNext(now, timeline));
    }

    [Fact]
    public void FindNext_is_strict_about_current_instant()
    {
        var timeline = PrayerTimeline.BuildDay(Date, ApiTimes(), PrayerSettings.Default, new Dictionary<PrayerName, TimeOnly>());
        var exactlyAtDhuhr = new DateTimeOffset(2026, 12, 11, 12, 14, 0, DushanbeOffset);

        var next = PrayerTimeline.FindNext(exactlyAtDhuhr, timeline);

        Assert.NotNull(next);
        Assert.Equal(PrayerName.Asr, next.Name);
    }
}
