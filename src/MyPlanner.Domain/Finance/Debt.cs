using MyPlanner.Domain.Common;

namespace MyPlanner.Domain.Finance;

public enum DebtDirection
{
    /// <summary>Я взял в долг.</summary>
    Borrowed = 0,

    /// <summary>Я дал в долг.</summary>
    Lent = 1,
}

public sealed record DebtPayment(Guid Id, decimal Amount, DateOnly Date, Guid? AccountId);

/// <summary>
/// Долг или заём вместе с историей платежей — один документ, поэтому долг и платежи меняются атомарно.
/// Получение займа не является доходом, возврат основной суммы — не расход и не доход.
/// </summary>
public sealed record Debt : IDocument
{
    public required Guid Id { get; init; }

    public required DebtDirection Direction { get; init; }

    public required string Counterparty { get; init; }

    public required decimal Principal { get; init; }

    public required DateOnly OpenedOn { get; init; }

    /// <summary>Счёт, на который пришли (или с которого ушли) деньги. null — долг уже существовал, остатки не меняются.</summary>
    public Guid? AccountId { get; init; }

    public DateOnly? DueDate { get; init; }

    public string? Note { get; init; }

    public IReadOnlyList<DebtPayment> Payments { get; init; } = [];

    public decimal Paid() => Payments.Sum(p => p.Amount);

    public decimal Remaining() => Principal - Paid();

    public bool IsClosed() => Remaining() <= 0;

    public bool IsOverdue(DateOnly today) => !IsClosed() && DueDate is { } due && due < today;

    public static Result<Debt> Create(
        DebtDirection direction,
        string? counterparty,
        decimal principal,
        DateOnly openedOn,
        Guid? accountId,
        DateOnly? dueDate,
        string? note)
    {
        var name = Money.CheckName(counterparty);
        if (name.IsFailure)
        {
            return Result.Fail<Debt>(name.Error);
        }

        var amount = Money.CheckPositive(principal);
        if (amount.IsFailure)
        {
            return Result.Fail<Debt>(amount.Error);
        }

        if (!Enum.IsDefined(direction) || dueDate < openedOn)
        {
            return Fail("finance.debt.dates", "Срок возврата не может быть раньше даты долга.");
        }

        return Result.Ok(new Debt
        {
            Id = Guid.NewGuid(),
            Direction = direction,
            Counterparty = name.Value,
            Principal = principal,
            OpenedOn = openedOn,
            AccountId = accountId,
            DueDate = dueDate,
            Note = Money.Note(note),
        });
    }

    /// <summary>
    /// Частичный или полный возврат. Повторный вызов с тем же идентификатором платежа ничего не меняет,
    /// поэтому двойное нажатие не создаёт двойной учёт.
    /// </summary>
    public Result<Debt> Repay(Guid paymentId, decimal amount, DateOnly date, Guid? accountId)
    {
        if (Payments.Any(p => p.Id == paymentId))
        {
            return Result.Ok(this);
        }

        var check = Money.CheckPositive(amount);
        if (check.IsFailure)
        {
            return Result.Fail<Debt>(check.Error);
        }

        if (amount > Remaining())
        {
            return Fail("finance.debt.overpay", "Сумма возврата больше остатка долга.");
        }

        if (date < OpenedOn)
        {
            return Fail("finance.debt.payment_date", "Возврат не может быть раньше даты долга.");
        }

        return Result.Ok(this with { Payments = [.. Payments, new DebtPayment(paymentId, amount, date, accountId)] });
    }

    public Debt RemovePayment(Guid paymentId) =>
        this with { Payments = Payments.Where(p => p.Id != paymentId).ToArray() };

    private static Result<Debt> Fail(string code, string message) =>
        Result.Fail<Debt>(new DomainError(code, message));
}
