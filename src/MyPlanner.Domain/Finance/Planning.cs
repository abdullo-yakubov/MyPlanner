using MyPlanner.Domain.Common;
using MyPlanner.Domain.Planning;

namespace MyPlanner.Domain.Finance;

/// <summary>Бюджет-конверт на месяц. Без категории — общий лимит расходов.</summary>
public sealed record Budget : IDocument
{
    public const int WarningPercent = 80;

    public required Guid Id { get; init; }

    public Guid? CategoryId { get; init; }

    public required decimal MonthlyLimit { get; init; }

    /// <summary>На одну категорию — один бюджет: идентификатор вычисляется из категории.</summary>
    public static Result<Budget> Create(Guid? categoryId, decimal monthlyLimit)
    {
        var check = Money.CheckPositive(monthlyLimit);
        return check.IsFailure
            ? Result.Fail<Budget>(check.Error)
            : Result.Ok(new Budget
            {
                Id = StableId.From($"budget:{categoryId?.ToString("N") ?? "total"}"),
                CategoryId = categoryId,
                MonthlyLimit = monthlyLimit,
            });
    }
}

public sealed record Contribution(Guid Id, decimal Amount, DateOnly Date);

/// <summary>
/// Финансовая цель. Если привязана к счёту, накоплено = остаток счёта.
/// Иначе накопления отмечаются вручную и на остатки счетов не влияют.
/// </summary>
public sealed record SavingsGoal : IDocument
{
    public required Guid Id { get; init; }

    public required string Name { get; init; }

    public required decimal Target { get; init; }

    public Guid? AccountId { get; init; }

    public DateOnly? Deadline { get; init; }

    public IReadOnlyList<Contribution> Contributions { get; init; } = [];

    public static Result<SavingsGoal> Create(string? name, decimal target, Guid? accountId, DateOnly? deadline)
    {
        var checkedName = Money.CheckName(name);
        if (checkedName.IsFailure)
        {
            return Result.Fail<SavingsGoal>(checkedName.Error);
        }

        var check = Money.CheckPositive(target);
        return check.IsFailure
            ? Result.Fail<SavingsGoal>(check.Error)
            : Result.Ok(new SavingsGoal
            {
                Id = Guid.NewGuid(),
                Name = checkedName.Value,
                Target = target,
                AccountId = accountId,
                Deadline = deadline,
            });
    }

    /// <summary>Отрицательная сумма — снятие из накоплений.</summary>
    public Result<SavingsGoal> Contribute(Guid contributionId, decimal amount, DateOnly date)
    {
        if (Contributions.Any(c => c.Id == contributionId))
        {
            return Result.Ok(this);
        }

        var check = Money.CheckPositive(Math.Abs(amount));
        if (check.IsFailure)
        {
            return Result.Fail<SavingsGoal>(check.Error);
        }

        if (Contributions.Sum(c => c.Amount) + amount < 0)
        {
            return Result.Fail<SavingsGoal>(new DomainError("finance.goal.negative", "Нельзя снять больше, чем накоплено."));
        }

        return Result.Ok(this with { Contributions = [.. Contributions, new Contribution(contributionId, amount, date)] });
    }
}

public sealed record RecurringCharge(DateOnly DueDate, DateOnly PaidOn, decimal Amount, Guid AccountId);

/// <summary>
/// Регулярный расход, подписка или напоминание об оплате (интернет, SIM-карта, сервисы).
/// История оплат хранится внутри: отметка об оплате и сам расход — одно изменение.
/// </summary>
public sealed record RecurringPayment : IDocument
{
    public const int MaxReminderDays = 30;

    public required Guid Id { get; init; }

    public required string Name { get; init; }

    public required decimal Amount { get; init; }

    public required Guid AccountId { get; init; }

    public Guid? CategoryId { get; init; }

    public required RecurrenceFrequency Frequency { get; init; }

    public required DateOnly FirstDue { get; init; }

    /// <summary>Номер ближайшего неоплаченного периода, считая от первой даты.</summary>
    public int PeriodIndex { get; init; }

    public int ReminderDaysBefore { get; init; } = 3;

    public bool IsSubscription { get; init; }

    public bool IsActive { get; init; } = true;

    public IReadOnlyList<RecurringCharge> Charges { get; init; } = [];

    /// <summary>Даты считаются от первой, чтобы 31-е число не сползало на 28-е.</summary>
    public DateOnly NextDue() => Frequency switch
    {
        RecurrenceFrequency.Daily => FirstDue.AddDays(PeriodIndex),
        RecurrenceFrequency.Weekly => FirstDue.AddDays(7 * PeriodIndex),
        RecurrenceFrequency.Monthly => FirstDue.AddMonths(PeriodIndex),
        _ => FirstDue.AddYears(PeriodIndex),
    };

    public bool NeedsReminder(DateOnly today) => IsActive && today >= NextDue().AddDays(-ReminderDaysBefore);

    public static Result<RecurringPayment> Create(
        string? name,
        decimal amount,
        Guid accountId,
        Guid? categoryId,
        RecurrenceFrequency frequency,
        DateOnly firstDue,
        int reminderDaysBefore,
        bool isSubscription)
    {
        var checkedName = Money.CheckName(name);
        if (checkedName.IsFailure)
        {
            return Result.Fail<RecurringPayment>(checkedName.Error);
        }

        var check = Money.CheckPositive(amount);
        if (check.IsFailure)
        {
            return Result.Fail<RecurringPayment>(check.Error);
        }

        if (accountId == Guid.Empty || !Enum.IsDefined(frequency) || reminderDaysBefore is < 0 or > MaxReminderDays)
        {
            return Fail("finance.recurring", $"Выберите счёт и период; напоминание — от 0 до {MaxReminderDays} дней.");
        }

        return Result.Ok(new RecurringPayment
        {
            Id = Guid.NewGuid(),
            Name = checkedName.Value,
            Amount = amount,
            AccountId = accountId,
            CategoryId = categoryId,
            Frequency = frequency,
            FirstDue = firstDue,
            ReminderDaysBefore = reminderDaysBefore,
            IsSubscription = isSubscription,
        });
    }

    /// <summary>
    /// Отмечает оплату периода <paramref name="dueDate"/>. Повторная оплата того же периода ничего не меняет.
    /// </summary>
    public Result<RecurringPayment> Pay(DateOnly dueDate, DateOnly paidOn)
    {
        if (Charges.Any(c => c.DueDate == dueDate))
        {
            return Result.Ok(this);
        }

        if (!IsActive || dueDate != NextDue())
        {
            return Fail("finance.recurring.period", "Этот платёж уже неактуален. Обновите список.");
        }

        return Result.Ok(this with
        {
            PeriodIndex = PeriodIndex + 1,
            Charges = [.. Charges, new RecurringCharge(dueDate, paidOn, Amount, AccountId)],
        });
    }

    /// <summary>Пропускает ближайший период без расхода.</summary>
    public RecurringPayment Skip() => this with { PeriodIndex = PeriodIndex + 1 };

    private static Result<RecurringPayment> Fail(string code, string message) =>
        Result.Fail<RecurringPayment>(new DomainError(code, message));
}

/// <summary>Настройки финансового раздела.</summary>
public sealed record FinanceSettings : IDocument
{
    public static readonly Guid SingletonId = StableId.From("finance-settings");

    public Guid Id { get; init; } = SingletonId;

    public bool HideBalances { get; init; }

    public string Currency { get; init; } = Money.DefaultCurrency;
}
