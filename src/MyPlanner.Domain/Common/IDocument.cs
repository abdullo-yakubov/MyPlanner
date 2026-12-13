using System.Security.Cryptography;
using System.Text;

namespace MyPlanner.Domain.Common;

/// <summary>Объект, который хранится целиком как документ.</summary>
public interface IDocument
{
    Guid Id { get; }
}

public static class StableId
{
    /// <summary>
    /// Один и тот же ключ всегда даёт один и тот же идентификатор.
    /// Благодаря этому повторный импорт или повторный перенос не создаёт дубликатов.
    /// </summary>
    public static Guid From(string key) => new(SHA256.HashData(Encoding.UTF8.GetBytes(key)).AsSpan(0, 16));

    public static Guid ForDate(DateOnly date) => From(FormattableString.Invariant($"date:{date.DayNumber}"));
}
