using MyPlanner.Domain.Finance;

namespace MyPlanner.SharedUI;

public static class FinanceUi
{
    public const string Hidden = "••••";

    /// <summary>Сумма с валютой. Пока настройки не загружены или баланс скрыт, цифры не показываются.</summary>
    public static string Amount(decimal amount, FinanceSettings? settings) =>
        settings is null || settings.HideBalances
            ? Hidden
            : $"{amount.ToString("N2", Ui.Russian)} {settings.Currency}";

    public static string AccountType(AccountType type) => type switch
    {
        Domain.Finance.AccountType.Cash => "наличные",
        Domain.Finance.AccountType.Bank => "банк",
        _ => "накопительный",
    };

    /// <summary>Знак движения для истории: приход, расход или перемещение.</summary>
    public static string Sign(EntryKind kind) => kind switch
    {
        EntryKind.Income or EntryKind.LoanReceived or EntryKind.LoanReturned => "+",
        EntryKind.Transfer => "⇄ ",
        _ => "−",
    };
}
