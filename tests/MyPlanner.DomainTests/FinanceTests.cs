using MyPlanner.Domain.Finance;
using MyPlanner.Domain.Planning;
using Xunit;

namespace MyPlanner.DomainTests;

public sealed class FinanceTests
{
    private static readonly DateOnly Today = new(2026, 12, 11);

    private readonly Account _cash = Account.Create("Наличные", AccountType.Cash, 1000m).Value;
    private readonly Account _bank = Account.Create("Карта", AccountType.Bank, 0m).Value;

    [Theory]
    [InlineData("0")]
    [InlineData("-1")]
    [InlineData("1.005")]
    [InlineData("1000000000001")]
    public void Invalid_amounts_are_rejected(string amount)
    {
        var value = decimal.Parse(amount, System.Globalization.CultureInfo.InvariantCulture);

        Assert.True(Money.CheckPositive(value).IsFailure);
    }

    [Fact]
    public void Transfer_moves_money_without_counting_as_income_or_expense()
    {
        var book = Book(transactions: [Tx(TransactionKind.Transfer, 300m, to: _bank.Id)]);

        Assert.Equal(700m, book.Balance(_cash.Id));
        Assert.Equal(300m, book.Balance(_bank.Id));
        Assert.Equal(1000m, book.TotalBalance());
        var summary = book.Summary(Today, Today);
        Assert.Equal((0m, 0m), (summary.Income, summary.Expense));
    }

    [Fact]
    public void Transfer_to_the_same_account_is_rejected()
    {
        var result = Transaction.Create(
            Guid.NewGuid(), TransactionKind.Transfer, 10m, Today, _cash.Id, _cash.Id, null, null);

        Assert.True(result.IsFailure);
    }

    [Fact]
    public void Loan_changes_balance_but_is_neither_income_nor_expense()
    {
        var debt = Debt.Create(DebtDirection.Borrowed, "Друг", 500m, Today, _cash.Id, null, null).Value
            .Repay(Guid.NewGuid(), 200m, Today, _cash.Id).Value;
        var book = Book(debts: [debt]);

        Assert.Equal(1300m, book.Balance(_cash.Id));
        Assert.Equal(300m, book.IOwe());
        Assert.Equal(0m, book.OwedToMe());
        var summary = book.Summary(Today, Today);
        Assert.Equal((0m, 0m), (summary.Income, summary.Expense));
    }

    [Fact]
    public void Repayment_is_idempotent_and_cannot_exceed_the_remainder()
    {
        var payment = Guid.NewGuid();
        var debt = Debt.Create(DebtDirection.Lent, "Коллега", 100m, Today, null, null, null).Value;

        var once = debt.Repay(payment, 60m, Today, _cash.Id).Value;
        var twice = once.Repay(payment, 60m, Today, _cash.Id).Value;

        Assert.Single(twice.Payments);
        Assert.Equal(40m, twice.Remaining());
        Assert.True(twice.Repay(Guid.NewGuid(), 40.01m, Today, _cash.Id).IsFailure);
        Assert.True(twice.Repay(Guid.NewGuid(), 10m, Today.AddDays(-1), _cash.Id).IsFailure);
        Assert.True(twice.Repay(Guid.NewGuid(), 40m, Today, _cash.Id).Value.IsClosed());
    }

    [Theory]
    [InlineData("79.99", BudgetLevel.Normal)]
    [InlineData("80", BudgetLevel.Warning)]
    [InlineData("100", BudgetLevel.Exceeded)]
    public void Budget_level_follows_thresholds(string spent, BudgetLevel expected)
    {
        var amount = decimal.Parse(spent, System.Globalization.CultureInfo.InvariantCulture);
        var book = Book(
            transactions: [Tx(TransactionKind.Expense, amount)],
            budgets: [Budget.Create(null, 100m).Value]);

        Assert.Equal(expected, Assert.Single(book.BudgetStatuses(Today)).Level);
    }

    [Fact]
    public void Subcategory_expenses_count_towards_the_parent_budget_of_the_same_month_only()
    {
        var parent = Category.BuiltIn.First(c => !c.IsIncome);
        var child = Category.Create("Фрукты", false, parent).Value;
        var book = Book(
            categories: [child],
            transactions:
            [
                Tx(TransactionKind.Expense, 30m, category: child.Id),
                Tx(TransactionKind.Expense, 20m, category: parent.Id),
                Tx(TransactionKind.Expense, 999m, category: parent.Id, date: Today.AddMonths(-1)),
            ],
            budgets: [Budget.Create(parent.Id, 100m).Value]);

        Assert.Equal(50m, Assert.Single(book.BudgetStatuses(Today)).Spent);
        Assert.True(Category.Create("Глубже", false, child).IsFailure);
    }

    [Fact]
    public void One_category_has_one_budget_identifier()
    {
        var category = Category.BuiltIn[0].Id;

        Assert.Equal(Budget.Create(category, 10m).Value.Id, Budget.Create(category, 20m).Value.Id);
        Assert.NotEqual(Budget.Create(category, 10m).Value.Id, Budget.Create(null, 10m).Value.Id);
    }

    [Fact]
    public void Monthly_payment_on_the_31st_does_not_drift_and_is_paid_once()
    {
        var first = new DateOnly(2027, 1, 31);
        var payment = RecurringPayment.Create(
            "Интернет", 50m, _cash.Id, null, RecurrenceFrequency.Monthly, first, 3, false).Value;

        var paid = payment.Pay(first, first).Value;
        var again = paid.Pay(first, first).Value;

        Assert.Single(again.Charges);
        Assert.Equal(new DateOnly(2027, 2, 28), again.NextDue());
        Assert.Equal(new DateOnly(2027, 3, 31), again.Skip().NextDue());
        Assert.True(again.Pay(new DateOnly(2027, 3, 31), first).IsFailure);
        Assert.Equal(950m, Book(recurring: [again]).Balance(_cash.Id));
    }

    [Fact]
    public void Savings_cannot_be_withdrawn_below_zero()
    {
        var goal = SavingsGoal.Create("Ноутбук", 1000m, null, null).Value
            .Contribute(Guid.NewGuid(), 100m, Today).Value;

        Assert.True(goal.Contribute(Guid.NewGuid(), -101m, Today).IsFailure);
        Assert.Equal(60m, Book().Saved(goal.Contribute(Guid.NewGuid(), -40m, Today).Value));
    }

    [Theory]
    [InlineData("=1+1", "'=1+1")]
    [InlineData("@cmd", "'@cmd")]
    [InlineData("a,b", "\"a,b\"")]
    [InlineData("say \"hi\"", "\"say \"\"hi\"\"\"")]
    public void Csv_cells_are_escaped(string value, string expected) =>
        Assert.Equal(expected, FinanceCsv.Escape(value));

    [Fact]
    public void Csv_contains_only_the_requested_period_with_invariant_amounts()
    {
        var book = Book(transactions:
        [
            Tx(TransactionKind.Expense, 12.5m),
            Tx(TransactionKind.Expense, 99m, date: Today.AddDays(-40)),
        ]);

        var lines = FinanceCsv.Write(book, Today, Today).Split("\r\n", StringSplitOptions.RemoveEmptyEntries);

        Assert.Equal(2, lines.Length);
        Assert.StartsWith("2026-12-11,Расход,12.50,TJS,Наличные,", lines[1], StringComparison.Ordinal);
    }

    private Transaction Tx(
        TransactionKind kind,
        decimal amount,
        Guid? to = null,
        Guid? category = null,
        DateOnly? date = null) =>
        Transaction.Create(Guid.NewGuid(), kind, amount, date ?? Today, _cash.Id, to, category, null).Value;

    private FinanceBook Book(
        IReadOnlyList<Category>? categories = null,
        IReadOnlyList<Transaction>? transactions = null,
        IReadOnlyList<Debt>? debts = null,
        IReadOnlyList<Budget>? budgets = null,
        IReadOnlyList<RecurringPayment>? recurring = null) =>
        new([_cash, _bank], categories ?? [], transactions ?? [], debts ?? [], [], budgets ?? [], recurring ?? [], new FinanceSettings());
}
