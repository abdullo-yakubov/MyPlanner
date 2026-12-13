using MyPlanner.Application.Records;
using MyPlanner.Domain.Common;
using MyPlanner.Domain.Finance;

namespace MyPlanner.Application.Finance;

/// <summary>
/// Загрузка финансовых данных и операции, которым нужна проверка связей.
/// Изменения одного долга или регулярного платежа выполняются через <see cref="RecordService.ChangeAsync{T}"/>:
/// чтение, проверка остатка и запись идут под одной блокировкой.
/// </summary>
public sealed class FinanceService(RecordService records)
{
    public async Task<Result<FinanceBook>> LoadAsync(CancellationToken cancellationToken)
    {
        var accounts = await records.ListAsync<Account>(cancellationToken).ConfigureAwait(false);
        var categories = await records.ListAsync<Category>(cancellationToken).ConfigureAwait(false);
        var transactions = await records.ListAsync<Transaction>(cancellationToken).ConfigureAwait(false);
        var debts = await records.ListAsync<Debt>(cancellationToken).ConfigureAwait(false);
        var goals = await records.ListAsync<SavingsGoal>(cancellationToken).ConfigureAwait(false);
        var budgets = await records.ListAsync<Budget>(cancellationToken).ConfigureAwait(false);
        var recurring = await records.ListAsync<RecurringPayment>(cancellationToken).ConfigureAwait(false);
        var settings = await records.ListAsync<FinanceSettings>(cancellationToken).ConfigureAwait(false);

        // Неполные данные дали бы неверные остатки, поэтому любая ошибка чтения отменяет загрузку целиком.
        Result[] all = [accounts, categories, transactions, debts, goals, budgets, recurring, settings];
        if (all.FirstOrDefault(r => r.IsFailure) is { } failed)
        {
            return Result.Fail<FinanceBook>(failed.Error);
        }

        return Result.Ok(new FinanceBook(
            accounts.Value,
            categories.Value,
            transactions.Value,
            debts.Value,
            goals.Value,
            budgets.Value,
            recurring.Value,
            settings.Value.Count > 0 ? settings.Value[0] : new FinanceSettings()));
    }

    /// <summary>Счёт с историей нельзя удалить — только скрыть, иначе остатки и отчёты станут неверными.</summary>
    public async Task<Result> RemoveAccountAsync(Guid accountId, CancellationToken cancellationToken)
    {
        var book = await LoadAsync(cancellationToken).ConfigureAwait(false);
        if (book.IsFailure)
        {
            return Result.Fail(book.Error);
        }

        return book.Value.IsAccountUsed(accountId)
            ? await records.ChangeAsync<Account>(accountId, a => Result.Ok(a with { IsArchived = true }), cancellationToken).ConfigureAwait(false)
            : await records.DeleteAsync<Account>(accountId, cancellationToken).ConfigureAwait(false);
    }
}
