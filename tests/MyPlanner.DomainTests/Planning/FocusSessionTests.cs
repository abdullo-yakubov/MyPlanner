using MyPlanner.Domain.Planning;
using Xunit;

namespace MyPlanner.DomainTests.Planning;

public sealed class FocusSessionTests
{
    private static readonly DateTimeOffset Start = new(2026, 12, 11, 18, 50, 0, TimeSpan.Zero);

    [Fact]
    public void Elapsed_excludes_pauses()
    {
        var session = FocusSession.Start(null, 25, Start).Value
            .Pause(Start.AddMinutes(10)).Value
            .Resume(Start.AddMinutes(30)).Value;

        Assert.Equal(TimeSpan.FromMinutes(15), session.Elapsed(Start.AddMinutes(35)));
        Assert.Equal(TimeSpan.FromMinutes(10), session.Remaining(Start.AddMinutes(35)));
    }

    [Fact]
    public void Stopping_while_paused_does_not_count_the_pause()
    {
        var session = FocusSession.Start(null, null, Start).Value
            .Pause(Start.AddMinutes(10)).Value
            .Stop(Start.AddHours(3)).Value;

        Assert.Equal(TimeSpan.FromMinutes(10), session.Elapsed(Start.AddDays(1)));
        Assert.Equal("focus.already_stopped", session.Stop(Start.AddHours(4)).Error.Code);
    }

    [Fact]
    public void Clock_moved_backwards_never_gives_negative_time()
    {
        var session = FocusSession.Start(null, null, Start).Value;

        Assert.Equal(TimeSpan.Zero, session.Elapsed(Start.AddHours(-1)));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(481)]
    public void Duration_outside_the_range_is_rejected(int minutes)
    {
        Assert.Equal("focus.duration.range", FocusSession.Start(null, minutes, Start).Error.Code);
    }
}
