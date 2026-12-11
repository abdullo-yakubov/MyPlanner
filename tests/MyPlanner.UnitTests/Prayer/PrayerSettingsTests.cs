using Xunit;
using MyPlanner.Domain.Prayer;

namespace MyPlanner.UnitTests.Prayer;

public sealed class PrayerSettingsTests
{
    [Fact]
    public void Default_uses_muslim_world_league_and_hanafi_school_without_offsets()
    {
        var settings = PrayerSettings.Default;

        Assert.Equal(3, settings.MethodId);
        Assert.Equal(AsrSchool.Hanafi, settings.AsrSchool);
        Assert.All(settings.OffsetMinutes.Values, minutes => Assert.Equal(0, minutes));
    }

    [Fact]
    public void Create_rejects_unknown_calculation_method()
    {
        var result = PrayerSettings.Create(999, AsrSchool.Hanafi, null);

        Assert.True(result.IsFailure);
        Assert.Equal("prayer.method.unknown", result.Error.Code);
    }

    [Theory]
    [InlineData(-61)]
    [InlineData(61)]
    public void Create_rejects_offset_outside_allowed_range(int minutes)
    {
        var result = PrayerSettings.Create(3, AsrSchool.Hanafi, new Dictionary<PrayerName, int> { [PrayerName.Fajr] = minutes });

        Assert.True(result.IsFailure);
        Assert.Equal("prayer.offset.range", result.Error.Code);
    }

    [Theory]
    [InlineData(-60)]
    [InlineData(60)]
    public void Create_accepts_offset_on_range_boundary(int minutes)
    {
        var result = PrayerSettings.Create(3, AsrSchool.Hanafi, new Dictionary<PrayerName, int> { [PrayerName.Fajr] = minutes });

        Assert.True(result.IsSuccess);
        Assert.Equal(minutes, result.Value.OffsetMinutes[PrayerName.Fajr]);
    }

    [Fact]
    public void Create_keeps_unspecified_offsets_at_zero()
    {
        var result = PrayerSettings.Create(3, AsrSchool.Standard, new Dictionary<PrayerName, int> { [PrayerName.Isha] = 3 });

        Assert.True(result.IsSuccess);
        Assert.Equal(0, result.Value.OffsetMinutes[PrayerName.Fajr]);
        Assert.Equal(3, result.Value.OffsetMinutes[PrayerName.Isha]);
    }
}
