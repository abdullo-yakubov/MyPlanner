using Xunit;
using MyPlanner.Application.Integration;
using MyPlanner.Application.Prayer;
using MyPlanner.Domain.Location;
using MyPlanner.Domain.Prayer;
using MyPlanner.UnitTests.Support;

namespace MyPlanner.UnitTests.Prayer;

public sealed class AladhanApiTests
{
    private static readonly GeoLocation Dushanbe = GeoLocation.Create(38.5598, 68.787).Value;

    private static PrayerSettings HanafiSettings => PrayerSettings.Create(3, AsrSchool.Hanafi, null).Value;

    [Fact]
    public void BuildCalendarUri_includes_method_school_and_timezone()
    {
        var settings = PrayerSettings.Create(3, AsrSchool.Hanafi, null).Value;

        var uri = AladhanApi.BuildCalendarUri(Dushanbe, 2026, 12, settings);

        Assert.Equal(AladhanApi.Host, uri.Host);
        Assert.Contains("/v1/calendar/2026/12", uri.AbsolutePath, StringComparison.Ordinal);
        Assert.Contains("method=3", uri.Query, StringComparison.Ordinal);
        Assert.Contains("school=1", uri.Query, StringComparison.Ordinal);
        Assert.Contains("timezonestring=Asia%2FDushanbe", uri.Query, StringComparison.Ordinal);
    }

    [Fact]
    public void ParseCalendar_fixture_returns_every_day_of_month()
    {
        var result = AladhanApi.ParseCalendar(
            TestFixtures.Read("aladhan-calendar-dushanbe-2026-12.json"), Dushanbe, 2026, 12, HanafiSettings);

        Assert.True(result.IsSuccess);
        Assert.Equal(31, result.Value.Count);
        Assert.Equal(new DateOnly(2026, 12, 1), result.Value[0].Date);
    }

    [Fact]
    public void ParseCalendar_fixture_strips_timezone_suffix_from_times()
    {
        var day = AladhanApi.ParseCalendar(
            TestFixtures.Read("aladhan-calendar-dushanbe-2026-12.json"), Dushanbe, 2026, 12, HanafiSettings).Value[0];

        Assert.Equal(new TimeOnly(5, 49), day.Times[PrayerName.Fajr]);
        Assert.Equal(new TimeOnly(7, 23), day.Times[PrayerName.Sunrise]);
        Assert.Equal(new TimeOnly(12, 14), day.Times[PrayerName.Dhuhr]);
        Assert.Equal(new TimeOnly(5, 39), day.Imsak);
    }

    [Fact]
    public void ParseCalendar_rejects_school_mismatch()
    {
        var standard = PrayerSettings.Create(3, AsrSchool.Standard, null).Value;

        var result = AladhanApi.ParseCalendar(
            TestFixtures.Read("aladhan-calendar-dushanbe-2026-12.json"), Dushanbe, 2026, 12, standard);

        Assert.True(result.IsFailure);
        Assert.Equal(ApiErrors.InvalidResponse, result.Error);
    }

    [Fact]
    public void ParseCalendar_rejects_coordinates_mismatch()
    {
        var otherCity = GeoLocation.Create(40.2833, 69.6167).Value;

        var result = AladhanApi.ParseCalendar(
            TestFixtures.Read("aladhan-calendar-dushanbe-2026-12.json"), otherCity, 2026, 12, HanafiSettings);

        Assert.True(result.IsFailure);
        Assert.Equal(ApiErrors.InvalidResponse, result.Error);
    }

    [Fact]
    public void ParseCalendar_rejects_wrong_day_count_for_month()
    {
        var result = AladhanApi.ParseCalendar(
            TestFixtures.Read("aladhan-calendar-dushanbe-2026-12.json"), Dushanbe, 2026, 2, HanafiSettings);

        Assert.True(result.IsFailure);
    }

    [Fact]
    public void SchoolName_maps_enum_to_api_values()
    {
        Assert.Equal("HANAFI", AladhanApi.SchoolName(AsrSchool.Hanafi));
        Assert.Equal("STANDARD", AladhanApi.SchoolName(AsrSchool.Standard));
    }
}
