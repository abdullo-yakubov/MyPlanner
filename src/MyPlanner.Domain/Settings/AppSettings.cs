using MyPlanner.Domain.Common;

namespace MyPlanner.Domain.Settings;

public enum ThemeMode
{
    System = 0,
    Light = 1,
    Dark = 2,
}

/// <summary>Настройки приложения. Создаются только через <see cref="Create"/>, чтобы инварианты всегда соблюдались.</summary>
public sealed record AppSettings
{
    public const int MinAutoLockMinutes = 1;
    public const int MaxAutoLockMinutes = 60;
    public const int DefaultAutoLockMinutes = 5;

    private AppSettings(ThemeMode theme, int autoLockMinutes, bool reducedMotion)
    {
        Theme = theme;
        AutoLockMinutes = autoLockMinutes;
        ReducedMotion = reducedMotion;
    }

    public ThemeMode Theme { get; }

    public int AutoLockMinutes { get; }

    public bool ReducedMotion { get; }

    public static AppSettings Default { get; } = new(ThemeMode.System, DefaultAutoLockMinutes, reducedMotion: false);

    public static Result<AppSettings> Create(ThemeMode theme, int autoLockMinutes, bool reducedMotion)
    {
        if (!Enum.IsDefined(theme))
        {
            return Result.Fail<AppSettings>(new DomainError("settings.theme.invalid", "Неизвестная тема оформления."));
        }

        if (autoLockMinutes is < MinAutoLockMinutes or > MaxAutoLockMinutes)
        {
            return Result.Fail<AppSettings>(new DomainError(
                "settings.autolock.range",
                $"Автоблокировка должна быть от {MinAutoLockMinutes} до {MaxAutoLockMinutes} минут."));
        }

        return Result.Ok(new AppSettings(theme, autoLockMinutes, reducedMotion));
    }
}
