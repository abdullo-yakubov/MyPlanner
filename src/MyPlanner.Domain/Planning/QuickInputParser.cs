using System.Globalization;
using System.Text.RegularExpressions;
using MyPlanner.Domain.Common;

namespace MyPlanner.Domain.Planning;

/// <summary>
/// Детерминированный разбор русской строки быстрого ввода, например
/// «Позвонить маме завтра в 18:00 #семья @Дом !высокий 15 мин».
/// Ничего не сохраняет: возвращает черновик, который пользователь подтверждает.
/// Нераспознанный текст остаётся в названии.
/// </summary>
public static partial class QuickInputParser
{
    private const string Start = @"(?<![\p{L}\p{N}])";
    private const string End = @"(?![\p{L}\p{N}])";
    private const RegexOptions Options = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;

    public static Result<TaskDraft> Parse(string? input, DateOnly today)
    {
        var text = input?.Trim() ?? string.Empty;
        if (text.Length > 500)
        {
            return Result.Fail<TaskDraft>(new DomainError("quick_input.too_long", "Строка слишком длинная."));
        }

        var tags = TagRegex().Matches(text).Select(m => m.Groups[1].Value).ToArray();
        text = TagRegex().Replace(text, " ");

        string? project = null;
        if (Take(ref text, ProjectRegex()) is { } projectMatch)
        {
            project = projectMatch.Groups[1].Value;
        }

        var priority = PlanPriority.None;
        var important = false;
        if (Take(ref text, PriorityRegex()) is { } priorityMatch)
        {
            switch (priorityMatch.Groups[1].Value.ToUpperInvariant())
            {
                case "ВЫСОКИЙ":
                    priority = PlanPriority.High;
                    break;
                case "СРЕДНИЙ":
                    priority = PlanPriority.Medium;
                    break;
                case "НИЗКИЙ":
                    priority = PlanPriority.Low;
                    break;
                default:
                    important = true;
                    break;
            }
        }

        RecurrenceRule? recurrence = null;
        if (Take(ref text, RecurrenceRegex()) is { } recurrenceMatch)
        {
            var frequency = recurrenceMatch.Groups["day"].Success ? RecurrenceFrequency.Daily
                : recurrenceMatch.Groups["week"].Success ? RecurrenceFrequency.Weekly
                : recurrenceMatch.Groups["month"].Success ? RecurrenceFrequency.Monthly
                : RecurrenceFrequency.Yearly;
            recurrence = RecurrenceRule.Create(frequency, 1, fromCompletion: false).Value;
        }

        var date = TakeDate(ref text, today);

        TimeOnly? time = null;
        if (Take(ref text, TimeRegex()) is { } timeMatch)
        {
            time = new TimeOnly(Number(timeMatch, 1), Number(timeMatch, 2));
        }

        int? estimate = null;
        if (Take(ref text, EstimateRegex()) is { } estimateMatch)
        {
            var minutes = Number(estimateMatch, 1);
            estimate = estimateMatch.Groups["hours"].Success ? minutes * 60 : minutes;
        }

        if (date is null && (time is not null || recurrence is not null))
        {
            date = today;
        }

        return new TaskDraft
        {
            Title = SpacesRegex().Replace(text, " ").Trim(),
            Tags = tags,
            Project = project,
            Priority = priority,
            IsImportant = important,
            Recurrence = recurrence,
            DueDate = date,
            DueTime = time,
            EstimateMinutes = estimate,
        }.Normalize();
    }

    private static DateOnly? TakeDate(ref string text, DateOnly today)
    {
        if (Take(ref text, RelativeDayRegex()) is { } relative)
        {
            return relative.Groups[1].Value.ToUpperInvariant() switch
            {
                "СЕГОДНЯ" => today,
                "ЗАВТРА" => today.AddDays(1),
                _ => today.AddDays(2),
            };
        }

        if (Take(ref text, InDaysRegex()) is { } inDays)
        {
            return today.AddDays(Number(inDays, 1));
        }

        if (Take(ref text, WeekdayRegex()) is { } weekday)
        {
            DayOfWeek target = weekday.Groups[1].Value.ToUpperInvariant() switch
            {
                "ПОНЕДЕЛЬНИК" => DayOfWeek.Monday,
                "ВТОРНИК" => DayOfWeek.Tuesday,
                "СРЕДУ" => DayOfWeek.Wednesday,
                "ЧЕТВЕРГ" => DayOfWeek.Thursday,
                "ПЯТНИЦУ" => DayOfWeek.Friday,
                "СУББОТУ" => DayOfWeek.Saturday,
                _ => DayOfWeek.Sunday,
            };
            var offset = ((int)target - (int)today.DayOfWeek + 7) % 7;
            return today.AddDays(offset == 0 ? 7 : offset);
        }

        var match = CalendarDateRegex().Match(text);
        if (!match.Success)
        {
            return null;
        }

        var day = Number(match, 1);
        var month = Number(match, 2);
        var hasYear = match.Groups[3].Success;
        var year = hasYear ? Number(match, 3) : today.Year;
        if (!IsValidDate(year, month, day))
        {
            return null;
        }

        var date = new DateOnly(year, month, day);
        if (!hasYear && date < today)
        {
            if (!IsValidDate(year + 1, month, day))
            {
                return null;
            }

            date = new DateOnly(year + 1, month, day);
        }

        text = text.Remove(match.Index, match.Length).Insert(match.Index, " ");
        return date;
    }

    private static bool IsValidDate(int year, int month, int day) =>
        year is >= 1 and <= 9999 && month is >= 1 and <= 12 && day >= 1 && day <= DateTime.DaysInMonth(year, month);

    private static int Number(Match match, int group) =>
        int.Parse(match.Groups[group].Value, NumberStyles.None, CultureInfo.InvariantCulture);

    private static Match? Take(ref string text, Regex regex)
    {
        var match = regex.Match(text);
        if (!match.Success)
        {
            return null;
        }

        text = text.Remove(match.Index, match.Length).Insert(match.Index, " ");
        return match;
    }

    [GeneratedRegex(@"(?<!\S)#([\p{L}\p{N}_-]+)", Options)]
    private static partial Regex TagRegex();

    [GeneratedRegex(@"(?<!\S)@([\p{L}\p{N}_-]+)", Options)]
    private static partial Regex ProjectRegex();

    [GeneratedRegex(@"(?<!\S)!(высокий|средний|низкий|важно)" + End, Options)]
    private static partial Regex PriorityRegex();

    [GeneratedRegex(
        Start + @"(?:(?<day>ежедневно|каждый\s+день)|(?<week>еженедельно|каждую\s+неделю)|(?<month>ежемесячно|каждый\s+месяц)|(?<year>ежегодно|каждый\s+год))" + End,
        Options)]
    private static partial Regex RecurrenceRegex();

    [GeneratedRegex(Start + @"(сегодня|послезавтра|завтра)" + End, Options)]
    private static partial Regex RelativeDayRegex();

    [GeneratedRegex(Start + @"через\s+([0-9]{1,3})\s+(?:день|дня|дней)" + End, Options)]
    private static partial Regex InDaysRegex();

    [GeneratedRegex(Start + @"(?:во|в)\s+(понедельник|вторник|среду|четверг|пятницу|субботу|воскресенье)" + End, Options)]
    private static partial Regex WeekdayRegex();

    [GeneratedRegex(Start + @"([0-9]{1,2})\.([0-9]{1,2})(?:\.([0-9]{4}))?" + End, Options)]
    private static partial Regex CalendarDateRegex();

    [GeneratedRegex(Start + @"(?:в\s+)?([01]?[0-9]|2[0-3]):([0-5][0-9])" + End, Options)]
    private static partial Regex TimeRegex();

    [GeneratedRegex(Start + @"([0-9]{1,3})\s*(?:(?<hours>часов|часа|час|ч)|минуты|минута|минут|мин)" + End, Options)]
    private static partial Regex EstimateRegex();

    [GeneratedRegex(@"\s+")]
    private static partial Regex SpacesRegex();
}
