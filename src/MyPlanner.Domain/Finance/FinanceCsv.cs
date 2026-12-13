using System.Globalization;
using System.Text;

namespace MyPlanner.Domain.Finance;

/// <summary>Экспорт операций в CSV (RFC 4180, разделитель — запятая, дробная часть — через точку).</summary>
public static class FinanceCsv
{
    public static string Write(FinanceBook book, DateOnly from, DateOnly to)
    {
        ArgumentNullException.ThrowIfNull(book);

        var csv = new StringBuilder("Дата,Тип,Сумма,Валюта,Счёт,Счёт получателя,Категория,Описание\r\n");
        foreach (var e in book.Entries.Where(e => e.Date >= from && e.Date <= to).OrderBy(e => e.Date))
        {
            string[] cells =
            [
                e.Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                Name(e.Kind),
                e.Amount.ToString("0.00", CultureInfo.InvariantCulture),
                book.Settings.Currency,
                e.AccountId is null ? string.Empty : book.AccountName(e.AccountId),
                e.ToAccountId is null ? string.Empty : book.AccountName(e.ToAccountId),
                e.CategoryId is null ? string.Empty : book.CategoryName(e.CategoryId),
                e.Title,
            ];
            csv.AppendJoin(',', cells.Select(Escape)).Append("\r\n");
        }

        return csv.ToString();
    }

    public static string Name(EntryKind kind) => kind switch
    {
        EntryKind.Income => "Доход",
        EntryKind.Expense => "Расход",
        EntryKind.Transfer => "Перевод",
        EntryKind.LoanReceived => "Получен заём",
        EntryKind.LoanGiven => "Выдан заём",
        EntryKind.DebtRepaid => "Возврат долга",
        _ => "Мне вернули долг",
    };

    /// <summary>
    /// Экранирует ячейку. Текст, начинающийся с =, +, -, @, получает апостроф,
    /// чтобы табличный редактор не выполнил его как формулу.
    /// </summary>
    public static string Escape(string value)
    {
        ArgumentNullException.ThrowIfNull(value);

        if (value.Length > 0 && value[0] is '=' or '+' or '-' or '@' or '\t' or '\r')
        {
            value = "'" + value;
        }

        return value.AsSpan().IndexOfAny(",\"\r\n") >= 0
            ? "\"" + value.Replace("\"", "\"\"", StringComparison.Ordinal) + "\""
            : value;
    }
}
