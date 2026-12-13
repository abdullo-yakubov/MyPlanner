using MyPlanner.Domain.Common;

namespace MyPlanner.Domain.Finance;

public enum TransactionKind
{
    Income = 0,
    Expense = 1,
    Transfer = 2,
}

/// <summary>
/// Обычная операция. Перевод между своими счетами — одна запись с двумя счетами:
/// он меняет оба остатка одновременно и не считается ни доходом, ни расходом.
/// </summary>
public sealed record Transaction : IDocument
{
    public required Guid Id { get; init; }

    public required TransactionKind Kind { get; init; }

    public required decimal Amount { get; init; }

    public required DateOnly Date { get; init; }

    public required Guid AccountId { get; init; }

    public Guid? ToAccountId { get; init; }

    public Guid? CategoryId { get; init; }

    public string? Note { get; init; }

    public static Result<Transaction> Create(
        Guid id,
        TransactionKind kind,
        decimal amount,
        DateOnly date,
        Guid accountId,
        Guid? toAccountId,
        Guid? categoryId,
        string? note)
    {
        var amountCheck = Money.CheckPositive(amount);
        if (amountCheck.IsFailure)
        {
            return Result.Fail<Transaction>(amountCheck.Error);
        }

        if (!Enum.IsDefined(kind))
        {
            return Fail("finance.kind", "Неизвестный тип операции.");
        }

        if (accountId == Guid.Empty)
        {
            return Fail("finance.account.required", "Выберите счёт.");
        }

        var isTransfer = kind == TransactionKind.Transfer;
        if (isTransfer && (toAccountId is null || toAccountId == Guid.Empty || toAccountId == accountId))
        {
            return Fail("finance.transfer.accounts", "Для перевода выберите два разных счёта.");
        }

        return Result.Ok(new Transaction
        {
            Id = id,
            Kind = kind,
            Amount = amount,
            Date = date,
            AccountId = accountId,
            ToAccountId = isTransfer ? toAccountId : null,
            CategoryId = isTransfer ? null : categoryId,
            Note = Money.Note(note),
        });
    }

    private static Result<Transaction> Fail(string code, string message) =>
        Result.Fail<Transaction>(new DomainError(code, message));
}
