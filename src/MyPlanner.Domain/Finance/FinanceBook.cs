namespace MyPlanner.Domain.Finance;

public enum EntryKind
{
    Income,
    Expense,
    Transfer,
    LoanReceived,
    LoanGiven,
    DebtRepaid,
    LoanReturned,
}

/// <summary>Строка движения денег. Строится из операций, долгов и регулярных платежей и нигде не хранится.</summary>
public sealed record LedgerEntry(
    DateOnly Date,
    EntryKind Kind,
    decimal Amount,
    Guid? AccountId,
    Guid? ToAccountId,
    Guid? CategoryId,
    string Title,
    Guid SourceId);

public sealed record CategoryTotal(Guid? CategoryId, string Name, decimal Amount);

public sealed record PeriodSummary(decimal Income, decimal Expense, IReadOnlyList<CategoryTotal> ExpenseByCategory)
{
    public decimal Net => Income - Expense;
}

public enum BudgetLevel
{
    Normal,
    Warning,
    Exceeded,
}

public sealed record BudgetStatus(Budget Budget, string Name, decimal Spent, int Percent, BudgetLevel Level);

/// <summary>Все финансовые данные пользователя и расчёты по ним.</summary>
public sealed class FinanceBook
{
    private readonly Lazy<IReadOnlyList<LedgerEntry>> _entries;
    private readonly Dictionary<Guid, Category> _categories;

    public FinanceBook(
        IReadOnlyList<Account> accounts,
        IReadOnlyList<Category> customCategories,
        IReadOnlyList<Transaction> transactions,
        IReadOnlyList<Debt> debts,
        IReadOnlyList<SavingsGoal> goals,
        IReadOnlyList<Budget> budgets,
        IReadOnlyList<RecurringPayment> recurring,
        FinanceSettings settings)
    {
        ArgumentNullException.ThrowIfNull(customCategories);

        Accounts = accounts;
        Transactions = transactions;
        Debts = debts;
        Goals = goals;
        Budgets = budgets;
        Recurring = recurring;
        Settings = settings;

        // Сохранённая категория с тем же идентификатором заменяет встроенную (например, архивирует её).
        _categories = Category.BuiltIn.ToDictionary(c => c.Id);
        foreach (var category in customCategories)
        {
            _categories[category.Id] = category;
        }

        _entries = new Lazy<IReadOnlyList<LedgerEntry>>(BuildEntries);
    }

    public IReadOnlyList<Account> Accounts { get; }

    public IReadOnlyList<Transaction> Transactions { get; }

    public IReadOnlyList<Debt> Debts { get; }

    public IReadOnlyList<SavingsGoal> Goals { get; }

    public IReadOnlyList<Budget> Budgets { get; }

    public IReadOnlyList<RecurringPayment> Recurring { get; }

    public FinanceSettings Settings { get; }

    public IEnumerable<Category> Categories => _categories.Values.OrderBy(c => c.IsIncome).ThenBy(CategoryName);

    /// <summary>Все движения, новые сверху.</summary>
    public IReadOnlyList<LedgerEntry> Entries => _entries.Value;

    public string AccountName(Guid? id) => Accounts.FirstOrDefault(a => a.Id == id)?.Name ?? "—";

    public string CategoryName(Guid? id) =>
        id is { } key && _categories.TryGetValue(key, out var category) ? CategoryName(category) : "Без категории";

    public string CategoryName(Category category)
    {
        ArgumentNullException.ThrowIfNull(category);
        return category.ParentId is { } parent && _categories.TryGetValue(parent, out var root)
            ? $"{root.Name} / {category.Name}"
            : category.Name;
    }

    public decimal Balance(Guid accountId)
    {
        var balance = Accounts.FirstOrDefault(a => a.Id == accountId)?.OpeningBalance ?? 0m;
        foreach (var entry in Entries)
        {
            if (entry.AccountId == accountId)
            {
                balance += entry.Kind is EntryKind.Income or EntryKind.LoanReceived or EntryKind.LoanReturned
                    ? entry.Amount
                    : -entry.Amount;
            }

            if (entry.Kind == EntryKind.Transfer && entry.ToAccountId == accountId)
            {
                balance += entry.Amount;
            }
        }

        return balance;
    }

    public decimal TotalBalance() => Accounts.Sum(a => Balance(a.Id));

    public decimal IOwe() => Debts.Where(d => d.Direction == DebtDirection.Borrowed).Sum(d => d.Remaining());

    public decimal OwedToMe() => Debts.Where(d => d.Direction == DebtDirection.Lent).Sum(d => d.Remaining());

    public decimal Saved(SavingsGoal goal)
    {
        ArgumentNullException.ThrowIfNull(goal);
        return goal.AccountId is { } account ? Math.Max(0m, Balance(account)) : goal.Contributions.Sum(c => c.Amount);
    }

    /// <summary>Доходы и расходы за период включительно. Переводы и движения по долгам не учитываются.</summary>
    public PeriodSummary Summary(DateOnly from, DateOnly to)
    {
        var period = Entries.Where(e => e.Date >= from && e.Date <= to).ToArray();
        var expenses = period.Where(e => e.Kind == EntryKind.Expense).ToArray();

        var byCategory = expenses
            .GroupBy(e => e.CategoryId)
            .Select(g => new CategoryTotal(g.Key, CategoryName(g.Key), g.Sum(e => e.Amount)))
            .OrderByDescending(c => c.Amount)
            .ToArray();

        return new PeriodSummary(
            period.Where(e => e.Kind == EntryKind.Income).Sum(e => e.Amount),
            expenses.Sum(e => e.Amount),
            byCategory);
    }

    /// <summary>Состояние бюджетов за календарный месяц даты <paramref name="date"/>.</summary>
    public IReadOnlyList<BudgetStatus> BudgetStatuses(DateOnly date)
    {
        var from = new DateOnly(date.Year, date.Month, 1);
        var to = from.AddMonths(1).AddDays(-1);
        var expenses = Entries.Where(e => e.Kind == EntryKind.Expense && e.Date >= from && e.Date <= to).ToArray();

        return Budgets
            .Select(budget =>
            {
                var spent = expenses.Where(e => BelongsTo(e.CategoryId, budget.CategoryId)).Sum(e => e.Amount);
                var percent = (int)Math.Min(999m, decimal.Floor(spent * 100m / budget.MonthlyLimit));
                var level = spent >= budget.MonthlyLimit ? BudgetLevel.Exceeded
                    : spent * 100m >= budget.MonthlyLimit * Budget.WarningPercent ? BudgetLevel.Warning
                    : BudgetLevel.Normal;
                var name = budget.CategoryId is null ? "Все расходы" : CategoryName(budget.CategoryId);
                return new BudgetStatus(budget, name, spent, percent, level);
            })
            .OrderByDescending(s => s.Percent)
            .ToArray();
    }

    public bool IsAccountUsed(Guid accountId) =>
        Entries.Any(e => e.AccountId == accountId || e.ToAccountId == accountId)
        || Recurring.Any(r => r.AccountId == accountId)
        || Goals.Any(g => g.AccountId == accountId);

    private bool BelongsTo(Guid? categoryId, Guid? budgetCategoryId) =>
        budgetCategoryId is null
        || categoryId == budgetCategoryId
        || (categoryId is { } id && _categories.TryGetValue(id, out var category) && category.ParentId == budgetCategoryId);

    private LedgerEntry[] BuildEntries()
    {
        var result = new List<LedgerEntry>();

        foreach (var t in Transactions)
        {
            var kind = t.Kind switch
            {
                TransactionKind.Income => EntryKind.Income,
                TransactionKind.Expense => EntryKind.Expense,
                _ => EntryKind.Transfer,
            };
            var title = t.Note ?? (kind == EntryKind.Transfer ? "Перевод" : CategoryName(t.CategoryId));
            result.Add(new LedgerEntry(t.Date, kind, t.Amount, t.AccountId, t.ToAccountId, t.CategoryId, title, t.Id));
        }

        foreach (var debt in Debts)
        {
            var borrowed = debt.Direction == DebtDirection.Borrowed;
            if (debt.AccountId is { } opened)
            {
                result.Add(new LedgerEntry(
                    debt.OpenedOn,
                    borrowed ? EntryKind.LoanReceived : EntryKind.LoanGiven,
                    debt.Principal,
                    opened,
                    null,
                    null,
                    $"{(borrowed ? "Взят заём" : "Выдан заём")}: {debt.Counterparty}",
                    debt.Id));
            }

            foreach (var payment in debt.Payments)
            {
                result.Add(new LedgerEntry(
                    payment.Date,
                    borrowed ? EntryKind.DebtRepaid : EntryKind.LoanReturned,
                    payment.Amount,
                    payment.AccountId,
                    null,
                    null,
                    $"{(borrowed ? "Возврат долга" : "Мне вернули")}: {debt.Counterparty}",
                    debt.Id));
            }
        }

        foreach (var item in Recurring)
        {
            result.AddRange(item.Charges.Select(charge => new LedgerEntry(
                charge.PaidOn, EntryKind.Expense, charge.Amount, charge.AccountId, null, item.CategoryId, item.Name, item.Id)));
        }

        return result.OrderByDescending(e => e.Date).ToArray();
    }
}
