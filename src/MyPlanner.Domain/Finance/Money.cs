using MyPlanner.Domain.Common;

namespace MyPlanner.Domain.Finance;

/// <summary>
/// Правила денежных сумм. Все суммы — <see cref="decimal"/> с двумя знаками после запятой;
/// в SQLite они лежат внутри JSON-документа и читаются без потери точности.
/// </summary>
public static class Money
{
    public const string DefaultCurrency = "TJS";
    public const decimal MaxAmount = 1_000_000_000_000m;
    public const int MaxNameLength = 80;
    public const int MaxNoteLength = 500;

    public static bool HasValidScale(decimal amount) => decimal.Round(amount, 2) == amount;

    public static Result CheckPositive(decimal amount) =>
        amount > 0 && amount <= MaxAmount && HasValidScale(amount)
            ? Result.Ok()
            : Result.Fail(new DomainError("finance.amount", "Сумма должна быть больше нуля и содержать не более двух знаков после запятой."));

    internal static Result<string> CheckName(string? name)
    {
        var trimmed = name?.Trim() ?? string.Empty;
        return trimmed.Length is > 0 and <= MaxNameLength
            ? Result.Ok(trimmed)
            : Result.Fail<string>(new DomainError("finance.name", $"Название: от 1 до {MaxNameLength} символов."));
    }

    internal static string? Note(string? note)
    {
        var trimmed = note?.Trim();
        if (string.IsNullOrEmpty(trimmed))
        {
            return null;
        }

        return trimmed.Length > MaxNoteLength ? trimmed[..MaxNoteLength] : trimmed;
    }
}
