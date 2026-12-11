using MyPlanner.Domain.Planning;
using Xunit;

namespace MyPlanner.DomainTests.Planning;

public sealed class RecurrenceRuleTests
{
    [Fact]
    public void Create_rejects_interval_below_one()
    {
        var result = RecurrenceRule.Create(RecurrenceFrequency.Daily, 0, fromCompletion: false);

        Assert.True(result.IsFailure);
        Assert.Equal("recurrence.interval.range", result.Error.Code);
    }

    [Fact]
    public void Create_rejects_interval_above_maximum()
    {
        var result = RecurrenceRule.Create(RecurrenceFrequency.Daily, RecurrenceRule.MaxInterval + 1, fromCompletion: false);

        Assert.True(result.IsFailure);
    }

    [Fact]
    public void Create_rejects_unknown_frequency()
    {
        var result = RecurrenceRule.Create((RecurrenceFrequency)99, 1, fromCompletion: false);

        Assert.True(result.IsFailure);
        Assert.Equal("recurrence.frequency.invalid", result.Error.Code);
    }

    [Fact]
    public void Scheduled_rule_advances_from_scheduled_date_not_completion()
    {
        var rule = RecurrenceRule.Create(RecurrenceFrequency.Weekly, 1, fromCompletion: false).Value;
        var scheduled = new DateOnly(2026, 12, 1);
        var completedLate = new DateOnly(2026, 12, 4);
        var today = new DateOnly(2026, 12, 4);

        var next = rule.NextOccurrence(scheduled, completedLate, today);

        Assert.Equal(new DateOnly(2026, 12, 8), next);
    }

    [Fact]
    public void Scheduled_rule_skips_missed_periods_without_duplicates()
    {
        var rule = RecurrenceRule.Create(RecurrenceFrequency.Daily, 1, fromCompletion: false).Value;
        var scheduled = new DateOnly(2026, 12, 1);
        var today = new DateOnly(2026, 12, 10);

        var next = rule.NextOccurrence(scheduled, scheduled, today);

        Assert.Equal(new DateOnly(2026, 12, 11), next);
    }

    [Fact]
    public void From_completion_rule_counts_from_completion_date()
    {
        var rule = RecurrenceRule.Create(RecurrenceFrequency.Daily, 3, fromCompletion: true).Value;
        var scheduled = new DateOnly(2026, 12, 1);
        var completed = new DateOnly(2026, 12, 5);
        var today = new DateOnly(2026, 12, 5);

        var next = rule.NextOccurrence(scheduled, completed, today);

        Assert.Equal(new DateOnly(2026, 12, 8), next);
    }

    [Fact]
    public void Monthly_rule_is_strictly_after_today()
    {
        var rule = RecurrenceRule.Create(RecurrenceFrequency.Monthly, 1, fromCompletion: false).Value;
        var scheduled = new DateOnly(2026, 1, 31);
        var today = new DateOnly(2026, 2, 28);

        var next = rule.NextOccurrence(scheduled, scheduled, today);

        Assert.True(next > today);
    }
}
