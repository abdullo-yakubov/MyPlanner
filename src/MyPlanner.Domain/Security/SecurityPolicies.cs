using MyPlanner.Domain.Common;

namespace MyPlanner.Domain.Security;

/// <summary>Правила формата PIN-кода. Хранение и хеширование выполняются вне домена.</summary>
public static class PinPolicy
{
    public const int MinLength = 4;
    public const int MaxLength = 8;

    public static Result Validate(string? pin)
    {
        if (string.IsNullOrEmpty(pin))
        {
            return Result.Fail(new DomainError("pin.empty", "Введите PIN-код."));
        }

        if (pin.Length is < MinLength or > MaxLength)
        {
            return Result.Fail(new DomainError("pin.length", $"PIN-код должен содержать от {MinLength} до {MaxLength} цифр."));
        }

        if (!pin.All(c => c is >= '0' and <= '9'))
        {
            return Result.Fail(new DomainError("pin.digits", "PIN-код должен состоять только из цифр."));
        }

        if (pin.All(c => c == pin[0]))
        {
            return Result.Fail(new DomainError("pin.trivial", "PIN-код не должен состоять из одинаковых цифр."));
        }

        return Result.Ok();
    }
}

/// <summary>Правило автоблокировки приложения после ухода в фон.</summary>
public static class AutoLockPolicy
{
    /// <summary>
    /// Возвращает true, если приложение нужно заблокировать.
    /// Если часы перевели назад (now раньше момента ухода в фон), блокировка выполняется (безопасный отказ).
    /// </summary>
    public static bool IsLockRequired(DateTimeOffset backgroundedAt, DateTimeOffset now, int timeoutMinutes)
    {
        if (timeoutMinutes < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(timeoutMinutes), "Таймаут должен быть не меньше 1 минуты.");
        }

        if (now < backgroundedAt)
        {
            return true;
        }

        return now - backgroundedAt >= TimeSpan.FromMinutes(timeoutMinutes);
    }
}
