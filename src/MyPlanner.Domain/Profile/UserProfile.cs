using MyPlanner.Domain.Common;

namespace MyPlanner.Domain.Profile;

/// <summary>Локальный профиль единственного пользователя приложения.</summary>
public sealed record UserProfile
{
    public const int MaxDisplayNameLength = 50;

    private UserProfile(string displayName)
    {
        DisplayName = displayName;
    }

    public string DisplayName { get; }

    public static Result<UserProfile> Create(string? displayName)
    {
        var name = displayName?.Trim() ?? string.Empty;

        if (name.Length is 0)
        {
            return Result.Fail<UserProfile>(new DomainError("profile.name.empty", "Введите имя."));
        }

        if (name.Length > MaxDisplayNameLength)
        {
            return Result.Fail<UserProfile>(new DomainError(
                "profile.name.too_long",
                $"Имя не должно превышать {MaxDisplayNameLength} символов."));
        }

        if (name.Any(char.IsControl))
        {
            return Result.Fail<UserProfile>(new DomainError("profile.name.invalid_chars", "Имя содержит недопустимые символы."));
        }

        return Result.Ok(new UserProfile(name));
    }
}
