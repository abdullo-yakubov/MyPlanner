using MyPlanner.Domain.Finance;
using MyPlanner.Domain.Notifications;
using MyPlanner.Domain.Planning;
using Xunit;

namespace MyPlanner.DomainTests;

public sealed class PaymentReminderTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 13, 0, 0, 0, TimeSpan.Zero);

    private static RecurringPayment Payment() => RecurringPayment.Create(
        "Интернет", 120m, Guid.NewGuid(), null, RecurrenceFrequency.Monthly, new DateOnly(2026, 12, 17), 2, true).Value;

    private static IReadOnlyList<PlannedNotification> Plan(RecurringPayment payment) =>
        [.. ReminderPlanner.Plan(new ReminderSources { Payments = [payment] }, new NotificationPreferences(), Now)
            .Where(n => n.Category == ReminderCategory.Payment)];

    [Fact]
    public void Payment_is_announced_in_advance_and_on_the_due_day_without_the_amount()
    {
        var planned = Plan(Payment());

        Assert.Equal([15, 17], planned.Select(n => n.At.Day).Order());
        Assert.All(planned, n =>
        {
            Assert.Equal("finance/recurring", n.Route);
            Assert.Contains("Интернет", n.Body, StringComparison.Ordinal);
            Assert.DoesNotContain("120", n.Body, StringComparison.Ordinal);
        });
    }

    [Fact]
    public void Paused_payment_is_not_announced() =>
        Assert.Empty(Plan(Payment() with { IsActive = false }));
}
