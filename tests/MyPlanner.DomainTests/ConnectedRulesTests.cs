using MyPlanner.Domain.Notifications;
using MyPlanner.Domain.Prayer;
using MyPlanner.Domain.Study;
using MyPlanner.Domain.Time;
using MyPlanner.Domain.Worship;
using Xunit;

namespace MyPlanner.DomainTests;

public sealed class ConnectedRulesTests
{
    // Семестр начинается в среду: чётность считается по календарным неделям, а не семидневкам.
    private static readonly Semester Autumn =
        Semester.Create("Осень", new DateOnly(2026, 9, 2), new DateOnly(2026, 12, 31), true).Value;

    [Theory]
    [InlineData(9, 6, true)]
    [InlineData(9, 7, false)]
    [InlineData(9, 14, true)]
    public void Week_parity_switches_on_Monday(int month, int day, bool numerator) =>
        Assert.Equal(numerator, Autumn.IsNumeratorWeek(new DateOnly(2026, month, day)));

    [Fact]
    public void Timetable_applies_week_parity_and_cancellation_for_a_single_date()
    {
        var subject = Subject.Create(Autumn.Id, "Алгоритмы", null).Value;
        var slot = ClassSlot.Create(
            subject.Id, DayOfWeek.Monday, new TimeOnly(9, 0), new TimeOnly(10, 30), WeekKind.Numerator, null).Value;
        var date = new DateOnly(2026, 9, 14);
        var cancel = new ClassChange
        {
            Id = ClassChange.IdFor(slot.Id, date),
            SlotId = slot.Id,
            Date = date,
            IsCancelled = true,
        };

        Assert.Empty(Timetable.On(new DateOnly(2026, 9, 7), [Autumn], [subject], [slot], []));
        Assert.True(Assert.Single(Timetable.On(date, [Autumn], [subject], [slot], [cancel])).IsCancelled);
        Assert.False(Assert.Single(Timetable.On(date.AddDays(14), [Autumn], [subject], [slot], [cancel])).IsCancelled);
    }

    [Fact]
    public void Flashcard_interval_grows_on_success_and_restarts_on_failure()
    {
        var today = new DateOnly(2026, 12, 13);
        var card = Flashcard.Create("вопрос", "ответ", today).Value;

        var second = card.Review(true, today).Review(true, today);
        var failed = second.Review(false, today);

        Assert.Equal(today.AddDays(4), second.DueOn);
        Assert.Equal(0, failed.Box);
        Assert.Equal(today.AddDays(1), failed.DueOn);
    }

    [Fact]
    public void Missed_fast_waits_for_make_up_and_future_days_cannot_be_marked()
    {
        var plan = RamadanPlan.Create(new DateOnly(2027, 2, 8), new DateOnly(2027, 3, 9), false).Value;
        var today = new DateOnly(2027, 2, 10);

        Assert.True(plan.Mark(today.AddDays(1), FastStatus.Fasted, today).IsFailure);

        var missed = plan.Mark(today, FastStatus.Missed, today).Value;
        Assert.Equal(today, Assert.Single(missed.AwaitingMakeUp));
        Assert.Empty(missed.MakeUp(today, new DateOnly(2027, 4, 1)).Value.AwaitingMakeUp);
    }

    [Fact]
    public void Mosque_difference_is_positive_when_the_mosque_is_later()
    {
        var calculated = new Dictionary<PrayerName, TimeOnly> { [PrayerName.Fajr] = new(5, 50) };
        var mosque = new Dictionary<PrayerName, TimeOnly>
        {
            [PrayerName.Fajr] = new(6, 0),
            [PrayerName.Isha] = new(19, 0),
        };

        Assert.Equal(10, Assert.Single(MosqueComparison.Compare(calculated, mosque)).Minutes);
    }

    [Fact]
    public void Replanning_yields_the_same_keys_and_disabled_categories_are_dropped()
    {
        var now = AppTimeZone.ToOffset(new DateTime(2026, 12, 13, 23, 30, 0));
        var sources = new ReminderSources
        {
            StudyItems = [StudyItem.Create(StudyItemKind.Exam, "Экзамен", new DateOnly(2026, 12, 16), null).Value],
        };
        var preferences = new NotificationPreferences { Disabled = [ReminderCategory.Sleep] };

        var first = ReminderPlanner.Plan(sources, preferences, now);
        var second = ReminderPlanner.Plan(sources, preferences, now.AddMinutes(5));

        var reminder = Assert.Single(first);
        Assert.Equal(ReminderCategory.Study, reminder.Category);
        Assert.Equal(AppTimeZone.ToOffset(new DateTime(2026, 12, 15, 7, 0, 0)), reminder.At);
        Assert.Equal(reminder.NumericId, Assert.Single(second).NumericId);
    }
}
