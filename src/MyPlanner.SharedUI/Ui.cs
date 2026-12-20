using System.Globalization;
using Microsoft.JSInterop;
using MyPlanner.Domain.Planning;
using MyPlanner.Domain.Time;

namespace MyPlanner.SharedUI;

/// <summary>Форматирование для интерфейса и небольшие вспомогательные действия.</summary>
public static class Ui
{
    public static readonly CultureInfo Russian = CultureInfo.GetCultureInfo("ru-RU");

    public static string Date(DateOnly date) => date.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture);

    public static string DayName(DateOnly date) => date.ToString("ddd, d MMM", Russian);

    public static string Time(TimeOnly time) => time.ToString("HH:mm", CultureInfo.InvariantCulture);

    public static string Time(DateTime time) => time.ToString("HH:mm", CultureInfo.InvariantCulture);

    /// <summary>Приветствие по времени суток.</summary>
    public static string Greeting(DateTime localNow) => localNow.Hour switch
    {
        >= 5 and < 12 => "Доброе утро",
        >= 12 and < 18 => "Добрый день",
        >= 18 and < 23 => "Добрый вечер",
        _ => "Доброй ночи",
    };

    public static string Duration(int minutes) => minutes switch
    {
        < 60 => FormattableString.Invariant($"{minutes} мин"),
        _ when minutes % 60 == 0 => FormattableString.Invariant($"{minutes / 60} ч"),
        _ => FormattableString.Invariant($"{minutes / 60} ч {minutes % 60} мин"),
    };

    /// <summary>Доля в процентах для CSS, всегда от 0 до 100.</summary>
    public static int Percent(int value, int total) => total <= 0 ? 0 : (int)Math.Clamp(value * 100L / total, 0, 100);

    /// <summary>«1 день», «3 дня», «11 дней» — склонение по правилам русского языка.</summary>
    public static string Days(int count)
    {
        var tens = Math.Abs(count) % 100;
        var units = tens % 10;
        var word = tens is >= 11 and <= 14 ? "дней" : units switch
        {
            1 => "день",
            2 or 3 or 4 => "дня",
            _ => "дней",
        };
        return string.Create(CultureInfo.InvariantCulture, $"{count} {word}");
    }

    /// <summary>Текущее местное время в часовом поясе приложения.</summary>
    public static DateTime LocalNow(TimeProvider clock) => Local(clock.GetUtcNow());

    public static DateTime Local(DateTimeOffset utc) => TimeZoneInfo.ConvertTime(utc, AppTimeZone.Zone).DateTime;

    public static string Priority(PlanPriority priority) => priority switch
    {
        PlanPriority.High => "высокий приоритет",
        PlanPriority.Medium => "средний приоритет",
        PlanPriority.Low => "низкий приоритет",
        _ => "без приоритета",
    };

    public static string Frequency(RecurrenceFrequency frequency) => frequency switch
    {
        RecurrenceFrequency.Daily => "по дням",
        RecurrenceFrequency.Weekly => "по неделям",
        RecurrenceFrequency.Monthly => "по месяцам",
        _ => "по годам",
    };

    public static string Describe(TaskDraft draft)
    {
        ArgumentNullException.ThrowIfNull(draft);

        var parts = new List<string>();
        if (draft.DueDate is { } date)
        {
            parts.Add(draft.DueTime is { } time ? $"{Date(date)} в {Time(time)}" : Date(date));
        }

        if (draft.Recurrence is { } recurrence)
        {
            parts.Add($"повтор {Frequency(recurrence.Frequency)}");
        }

        if (draft.Priority != PlanPriority.None)
        {
            parts.Add(Priority(draft.Priority));
        }

        if (draft.IsImportant)
        {
            parts.Add("важная");
        }

        if (draft.Project is not null)
        {
            parts.Add($"проект: {draft.Project}");
        }

        if (draft.Category is not null)
        {
            parts.Add($"категория: {draft.Category}");
        }

        parts.AddRange(draft.Tags.Select(tag => $"#{tag}"));

        if (draft.EstimateMinutes is { } minutes)
        {
            parts.Add(Duration(minutes));
        }

        return string.Join(" · ", parts);
    }

    /// <summary>Виброотклик, если устройство и WebView его поддерживают. Отсутствие поддержки — не ошибка.</summary>
    public static async Task VibrateAsync(IJSRuntime js, int milliseconds = 20)
    {
        ArgumentNullException.ThrowIfNull(js);
        try
        {
            await js.InvokeVoidAsync("navigator.vibrate", milliseconds);
        }
        catch (Exception ex) when (ex is JSException or JSDisconnectedException or InvalidOperationException)
        {
            // Вибрация — необязательное украшение.
        }
    }
}
