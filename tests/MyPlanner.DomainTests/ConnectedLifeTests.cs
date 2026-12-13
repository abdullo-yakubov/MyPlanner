using MyPlanner.Domain.Notifications;
using MyPlanner.Domain.People;
using MyPlanner.Domain.Worship;
using Xunit;

namespace MyPlanner.DomainTests;

public sealed class ConnectedLifeTests
{
    [Fact]
    public void Feb_29_birthday_moves_to_Feb_28_in_non_leap_year_and_stays_in_leap_year()
    {
        var person = Person.Create("Тест", Relation.Friend, 2, 29, 2000).Value;

        Assert.Equal(new DateOnly(2027, 2, 28), person.DateIn(2027));
        Assert.Equal(new DateOnly(2028, 2, 29), person.DateIn(2028));
        Assert.Equal(new DateOnly(2027, 2, 28), person.Next(new DateOnly(2026, 12, 12)));
        Assert.Equal(27, person.TurningAge(new DateOnly(2026, 12, 12)));
    }

    [Theory]
    [InlineData(2, 30)]
    [InlineData(4, 31)]
    [InlineData(13, 1)]
    [InlineData(1, 0)]
    public void Impossible_dates_are_rejected(int month, int day)
    {
        var result = Person.Create("Тест", Relation.Other, month, day, null);

        Assert.True(result.IsFailure);
        Assert.Equal("person.date", result.Error.Code);
    }

    [Theory]
    [InlineData(23, 0, true)]
    [InlineData(3, 30, true)]
    [InlineData(6, 59, true)]
    [InlineData(7, 0, false)]
    [InlineData(12, 0, false)]
    [InlineData(22, 59, false)]
    public void Quiet_hours_cross_midnight(int hour, int minute, bool expected)
    {
        var preferences = new NotificationPreferences();

        Assert.Equal(expected, preferences.IsQuiet(new TimeOnly(hour, minute)));
    }

    [Fact]
    public void Quiet_hours_can_be_disabled()
    {
        var preferences = new NotificationPreferences { QuietHoursEnabled = false };

        Assert.False(preferences.IsQuiet(new TimeOnly(3, 0)));
    }

    [Fact]
    public void Prayer_categories_are_quiet_hour_exceptions_by_default()
    {
        var preferences = new NotificationPreferences();

        Assert.Contains(ReminderCategory.Prayer, preferences.QuietExceptions);
        Assert.DoesNotContain(ReminderCategory.Task, preferences.QuietExceptions);
    }

    [Fact]
    public void Planned_notification_id_is_stable_positive_and_unique_per_key()
    {
        var at = new DateTimeOffset(2026, 12, 13, 9, 0, 0, TimeSpan.Zero);
        var a1 = new PlannedNotification("task:a", ReminderCategory.Task, at, "A", "a", "tasks", false);
        var a2 = new PlannedNotification("task:a", ReminderCategory.Task, at.AddHours(1), "A2", "a2", "tasks", true);
        var b = new PlannedNotification("task:b", ReminderCategory.Task, at, "B", "b", "tasks", false);

        Assert.Equal(a1.NumericId, a2.NumericId);
        Assert.NotEqual(a1.NumericId, b.NumericId);
        Assert.True(a1.NumericId >= 0);
    }

    [Fact]
    public void Dhikr_counter_counts_undoes_and_resets_per_day()
    {
        var day = new DateOnly(2026, 12, 12);
        var counter = DhikrCounter.Create("Субхана-Ллах", 33).Value;

        var tapped = counter.Tap(day).Tap(day).Tap(day);
        Assert.Equal(3, tapped.CountOn(day));
        Assert.Equal(2, tapped.Undo(day).CountOn(day));
        Assert.Equal(0, tapped.Reset(day).CountOn(day));
        Assert.Equal(0, tapped.CountOn(day.AddDays(1)));
        Assert.Equal(0, counter.Undo(day).CountOn(day));
    }

    [Fact]
    public void Notification_history_record_is_deduplicated_within_the_same_minute()
    {
        var now = new DateTimeOffset(2026, 12, 12, 9, 0, 10, TimeSpan.Zero);
        var first = NotificationRecord.From("task:a", ReminderCategory.Task, "T", "B", now);
        var second = NotificationRecord.From("task:a", ReminderCategory.Task, "T", "B", now.AddSeconds(20));
        var later = NotificationRecord.From("task:a", ReminderCategory.Task, "T", "B", now.AddMinutes(5));

        Assert.Equal(first.Id, second.Id);
        Assert.NotEqual(first.Id, later.Id);
    }
}
