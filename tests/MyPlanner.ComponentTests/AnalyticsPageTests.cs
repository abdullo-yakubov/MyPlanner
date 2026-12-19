using Bunit;
using Microsoft.Extensions.DependencyInjection;
using MyPlanner.Application;
using MyPlanner.Application.Abstractions;
using MyPlanner.Application.Records;
using MyPlanner.Domain.Finance;
using MyPlanner.Domain.Time;
using MyPlanner.SharedUI;
using Xunit;

namespace MyPlanner.ComponentTests;

public sealed class AnalyticsPageTests : BunitContext
{
    public AnalyticsPageTests()
    {
        Services.AddLogging();
        Services.AddSingleton(TimeProvider.System);
        Services.AddSingleton<ISettingsStore, FakeSettingsStore>();
        Services.AddSingleton<ISecureStorage, FakeSecureStorage>();
        Services.AddSingleton<IPinHasher, FakePinHasher>();
        Services.AddSingleton<IDocumentStore, InMemoryDocumentStore>();
        Services.AddSingleton<MyPlanner.Application.Integration.IJsonApiClient, OfflineApiClient>();
        Services.AddSingleton<MyPlanner.Application.Integration.IApiResponseCache, EmptyApiCache>();
        Services.AddSingleton<MyPlanner.Application.Planning.IFocusStore, EmptyFocusStore>();
        Services.AddSingleton<MyPlanner.Application.Planning.ITaskStore, PlanningPageTests.InMemoryTaskStore>();
        Services.AddApplication();
        Services.AddSharedUI();
    }

    [Fact]
    public async Task Finance_operation_kind_switch_changes_the_submit_action()
    {
        var records = Services.GetRequiredService<RecordService>();
        Assert.True((await records.SaveAsync(Account.Create("Карта", default, 100m).Value, CancellationToken.None)).IsSuccess);

        var page = Render<FinancePage>();

        page.WaitForAssertion(() => Assert.Equal("Записать расход", page.Find("form[data-form=transaction] button[type=submit]").TextContent.Trim()));

        page.Find("button[data-kind=Income]").Click();

        Assert.Equal("Записать доход", page.Find("form[data-form=transaction] button[type=submit]").TextContent.Trim());
        Assert.Equal("true", page.Find("button[data-kind=Income]").GetAttribute("aria-pressed"));
    }

    [Fact]
    public async Task Finance_card_shows_savings_progress_and_budgets_for_this_and_last_month()
    {
        var records = Services.GetRequiredService<RecordService>();
        var ct = CancellationToken.None;
        var today = DateOnly.FromDateTime(
            TimeZoneInfo.ConvertTime(TimeProvider.System.GetUtcNow(), AppTimeZone.Zone).DateTime);
        var account = Account.Create("Карта", default, 5000m).Value;
        var budget = Budget.Create(null, 1000m).Value;
        var goal = SavingsGoal.Create("Отпуск", 1000m, null, null).Value
            .Contribute(Guid.NewGuid(), 300m, today).Value;
        var thisMonth = Transaction.Create(
            Guid.NewGuid(), TransactionKind.Expense, 250m, today, account.Id, null, null, null).Value;
        var lastMonth = Transaction.Create(
            Guid.NewGuid(), TransactionKind.Expense, 500m, today.AddMonths(-1), account.Id, null, null, null).Value;

        Assert.True((await records.SaveAsync(account, ct)).IsSuccess);
        Assert.True((await records.SaveAsync(budget, ct)).IsSuccess);
        Assert.True((await records.SaveAsync(goal, ct)).IsSuccess);
        Assert.True((await records.SaveManyAsync<Transaction>([thisMonth, lastMonth], ct)).IsSuccess);

        var page = Render<AnalyticsPage>();

        page.WaitForAssertion(() =>
        {
            Assert.Contains("25% в этом месяце, 50% в прошлом", page.Markup, StringComparison.Ordinal);
            var savings = page.Find("[role=progressbar][aria-label='Накопления: Отпуск']");
            Assert.Equal("30", savings.GetAttribute("aria-valuenow"));
            var budgetBar = page.FindAll("[role=progressbar]")
                .Single(e => e.GetAttribute("aria-label")!.StartsWith("Бюджет: ", StringComparison.Ordinal));
            Assert.Equal("25", budgetBar.GetAttribute("aria-valuenow"));
        });
    }
}
