using MyPlanner.Domain.Common;

namespace MyPlanner.Domain.Notifications;

public enum ReminderCategory
{
    Task = 0,
    Event = 1,
    Prayer = 2,
    Ramadan = 3,
    Class = 4,
    Birthday = 5,
    Habit = 6,
    Sleep = 7,
    Goal = 8,
    Career = 9,
    Study = 10,
    Payment = 11,
}

public static class ReminderCategories
{
    public static IReadOnlyList<ReminderCategory> All { get; } = Enum.GetValues<ReminderCategory>();

    public static string Title(ReminderCategory category) => category switch
    {
        ReminderCategory.Task => "Задачи",
        ReminderCategory.Event => "События",
        ReminderCategory.Prayer => "Намаз",
        ReminderCategory.Ramadan => "Рамадан",
        ReminderCategory.Class => "Пары",
        ReminderCategory.Birthday => "Дни рождения",
        ReminderCategory.Habit => "Привычки",
        ReminderCategory.Sleep => "Сон",
        ReminderCategory.Goal => "Цели",
        ReminderCategory.Career => "Карьера",
        ReminderCategory.Study => "Учебные сроки",
        ReminderCategory.Payment => "Платежи",
        _ => category.ToString(),
    };
}

/// <summary>Настройки центра уведомлений.</summary>
public sealed record NotificationPreferences : IDocument
{
    public static readonly Guid SingleId = StableId.From("notification-preferences");

    public Guid Id { get; init; } = SingleId;

    public IReadOnlyList<ReminderCategory> Disabled { get; init; } = [];

    public bool Sound { get; init; } = true;

    public bool Vibration { get; init; } = true;

    public bool QuietHoursEnabled { get; init; } = true;

    public TimeOnly QuietFrom { get; init; } = new(23, 0);

    public TimeOnly QuietTo { get; init; } = new(7, 0);

    /// <summary>Категории, которые звучат и в тихие часы.</summary>
    public IReadOnlyList<ReminderCategory> QuietExceptions { get; init; } = [ReminderCategory.Prayer, ReminderCategory.Ramadan];

    public bool HideOnLockScreen { get; init; } = true;

    public int PrayerLeadMinutes { get; init; } = 30;

    public int EventLeadMinutes { get; init; } = 15;

    public bool JumuahReminder { get; init; } = true;

    public TimeOnly MorningTime { get; init; } = new(7, 0);

    public TimeOnly EveningTime { get; init; } = new(20, 0);

    public bool IsEnabled(ReminderCategory category) => !Disabled.Contains(category);

    /// <summary>Интервал может переходить через полночь (например, 23:00–07:00).</summary>
    public bool IsQuiet(TimeOnly time)
    {
        if (!QuietHoursEnabled || QuietFrom == QuietTo)
        {
            return false;
        }

        return QuietFrom < QuietTo ? time >= QuietFrom && time < QuietTo : time >= QuietFrom || time < QuietTo;
    }
}

/// <summary>
/// Запланированное напоминание. <see cref="Key"/> однозначно определяет источник,
/// поэтому повторное планирование заменяет напоминание, а не создаёт второе.
/// </summary>
public sealed record PlannedNotification(
    string Key,
    ReminderCategory Category,
    DateTimeOffset At,
    string Title,
    string Body,
    string Route,
    bool IsSilent)
{
    /// <summary>Положительный идентификатор для системного будильника и уведомления.</summary>
    public int NumericId => BitConverter.ToInt32(StableId.From(Key).ToByteArray(), 0) & int.MaxValue;
}

/// <summary>История доставленных уведомлений внутри приложения.</summary>
public sealed record NotificationRecord : IDocument
{
    public required Guid Id { get; init; }

    public required ReminderCategory Category { get; init; }

    public required string Title { get; init; }

    public required string Body { get; init; }

    public required DateTimeOffset DeliveredAtUtc { get; init; }

    public static NotificationRecord From(string key, ReminderCategory category, string title, string body, DateTimeOffset nowUtc) => new()
    {
        Id = StableId.From(FormattableString.Invariant($"{key}:{nowUtc.UtcDateTime:yyyyMMddHHmm}")),
        Category = category,
        Title = title,
        Body = body,
        DeliveredAtUtc = nowUtc,
    };
}
