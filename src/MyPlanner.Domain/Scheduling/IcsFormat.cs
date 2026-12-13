using System.Globalization;
using System.Text;
using MyPlanner.Domain.Common;
using MyPlanner.Domain.Planning;
using MyPlanner.Domain.Time;

namespace MyPlanner.Domain.Scheduling;

public sealed record IcsImport(IReadOnlyList<CalendarEvent> Events, int Skipped);

/// <summary>
/// Импорт и экспорт iCalendar (RFC 5545) в объёме, который поддерживает приложение:
/// VEVENT с SUMMARY, DTSTART, DTEND и RRULE из FREQ и INTERVAL.
/// События с более сложными правилами повтора пропускаются, а не искажаются.
/// </summary>
public static class IcsFormat
{
    public const int MaxLength = 1_000_000;
    public const int MaxEvents = 1000;

    private const string LocalPattern = "yyyyMMdd'T'HHmmss";

    public static string Export(IEnumerable<CalendarEvent> events, DateTimeOffset nowUtc)
    {
        ArgumentNullException.ThrowIfNull(events);

        var zone = AppTimeZone.Zone.Id;
        var text = new StringBuilder("BEGIN:VCALENDAR\r\nVERSION:2.0\r\nPRODID:-//MyPlanner//RU\r\n");
        foreach (var item in events)
        {
            text.Append("BEGIN:VEVENT\r\n")
                .Append("UID:").Append(item.Id.ToString("D")).Append("\r\n")
                .Append("DTSTAMP:").Append(nowUtc.UtcDateTime.ToString(LocalPattern, CultureInfo.InvariantCulture)).Append("Z\r\n")
                .Append("SUMMARY:").Append(Escape(item.Title)).Append("\r\n")
                .Append("DTSTART;TZID=").Append(zone).Append(':').Append(item.Start.ToString(LocalPattern, CultureInfo.InvariantCulture)).Append("\r\n")
                .Append("DTEND;TZID=").Append(zone).Append(':').Append(item.End.ToString(LocalPattern, CultureInfo.InvariantCulture)).Append("\r\n");

            if (item.Repeat is { } repeat)
            {
                text.Append("RRULE:FREQ=").Append(repeat.ToString().ToUpperInvariant())
                    .Append(";INTERVAL=").Append(item.RepeatInterval.ToString(CultureInfo.InvariantCulture)).Append("\r\n");
            }

            text.Append("END:VEVENT\r\n");
        }

        return text.Append("END:VCALENDAR\r\n").ToString();
    }

    public static Result<IcsImport> Import(string? content)
    {
        if (string.IsNullOrWhiteSpace(content))
        {
            return Fail("ics.empty", "Вставьте содержимое файла календаря.");
        }

        if (content.Length > MaxLength)
        {
            return Fail("ics.too_large", "Файл календаря слишком большой.");
        }

        // Длинные строки переносятся: продолжение начинается с пробела или табуляции.
        var unfolded = content.Replace("\r\n", "\n", StringComparison.Ordinal)
            .Replace("\n ", string.Empty, StringComparison.Ordinal)
            .Replace("\n\t", string.Empty, StringComparison.Ordinal);
        var lines = unfolded.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        if (lines.Length < 2 || lines[0] != "BEGIN:VCALENDAR" || lines[^1] != "END:VCALENDAR")
        {
            return Fail("ics.format", "Это не файл календаря iCalendar.");
        }

        var events = new List<CalendarEvent>();
        var skipped = 0;
        Dictionary<string, (string Parameters, string Value)>? current = null;
        var nested = 0;

        foreach (var line in lines)
        {
            if (line == "BEGIN:VEVENT")
            {
                current = new(StringComparer.OrdinalIgnoreCase);
                continue;
            }

            if (current is null)
            {
                continue;
            }

            if (line == "END:VEVENT")
            {
                if (Read(current) is { } parsed && events.Count < MaxEvents)
                {
                    events.Add(parsed);
                }
                else
                {
                    skipped++;
                }

                current = null;
                continue;
            }

            // Вложенные блоки (VALARM) не должны перезаписывать поля события.
            if (line.StartsWith("BEGIN:", StringComparison.Ordinal))
            {
                nested++;
            }
            else if (line.StartsWith("END:", StringComparison.Ordinal))
            {
                nested--;
            }
            else if (nested == 0 && line.IndexOf(':', StringComparison.Ordinal) is var colon and > 0)
            {
                var head = line[..colon].Split(';', 2);
                current[head[0]] = (head.Length > 1 ? head[1] : string.Empty, line[(colon + 1)..]);
            }
        }

        return events.Count == 0
            ? Fail("ics.no_events", "В файле нет событий, которые можно импортировать.")
            : Result.Ok(new IcsImport(events, skipped));
    }

    private static CalendarEvent? Read(Dictionary<string, (string Parameters, string Value)> fields)
    {
        if (!fields.TryGetValue("DTSTART", out var startField) || ReadTime(startField) is not { } start)
        {
            return null;
        }

        DateTime end;
        if (fields.TryGetValue("DTEND", out var endField))
        {
            if (ReadTime(endField) is not { } parsedEnd)
            {
                return null;
            }

            end = parsedEnd;
        }
        else
        {
            end = startField.Value.Length == 8 ? start.AddDays(1) : start.AddHours(1);
        }

        RecurrenceFrequency? repeat = null;
        var interval = 1;
        if (fields.TryGetValue("RRULE", out var rule))
        {
            foreach (var part in rule.Value.Split(';', StringSplitOptions.RemoveEmptyEntries))
            {
                var pair = part.Split('=', 2);
                if (pair is ["FREQ", var frequency] && Enum.TryParse<RecurrenceFrequency>(frequency, ignoreCase: true, out var value))
                {
                    repeat = value;
                }
                else if (pair is ["INTERVAL", var count] && int.TryParse(count, NumberStyles.None, CultureInfo.InvariantCulture, out var number))
                {
                    interval = number;
                }
                else
                {
                    return null;
                }
            }
        }

        var title = fields.TryGetValue("SUMMARY", out var summary) ? Unescape(summary.Value) : "Без названия";
        var uid = fields.TryGetValue("UID", out var uidField) ? uidField.Value : $"{title}|{startField.Value}";

        var validated = new CalendarEvent
        {
            Id = Guid.TryParse(uid, out var id) ? id : StableId.From("ics:" + uid),
            Title = title.Length > CalendarEvent.MaxTitleLength ? title[..CalendarEvent.MaxTitleLength] : title,
            Start = start,
            End = end,
            Repeat = repeat,
            RepeatInterval = interval,
        }.Validate();

        return validated.IsSuccess ? validated.Value : null;
    }

    private static DateTime? ReadTime((string Parameters, string Value) field)
    {
        var (parameters, value) = field;
        if (DateTime.TryParseExact(value, "yyyyMMdd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date))
        {
            return date;
        }

        var isUtc = value.EndsWith('Z');
        if (!DateTime.TryParseExact(value.TrimEnd('Z'), LocalPattern, CultureInfo.InvariantCulture, DateTimeStyles.None, out var time))
        {
            return null;
        }

        if (isUtc)
        {
            return DateTime.SpecifyKind(
                TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(time, DateTimeKind.Utc), AppTimeZone.Zone),
                DateTimeKind.Unspecified);
        }

        const string prefix = "TZID=";
        var zoneId = parameters.Split(';').FirstOrDefault(p => p.StartsWith(prefix, StringComparison.OrdinalIgnoreCase));
        if (zoneId is null || zoneId[prefix.Length..] == AppTimeZone.Zone.Id)
        {
            return time;
        }

        if (!TimeZoneInfo.TryFindSystemTimeZoneById(zoneId[prefix.Length..].Trim('"'), out var zone) || zone.IsInvalidTime(time))
        {
            return null;
        }

        return DateTime.SpecifyKind(TimeZoneInfo.ConvertTime(time, zone, AppTimeZone.Zone), DateTimeKind.Unspecified);
    }

    private static string Escape(string value) => value
        .Replace("\\", "\\\\", StringComparison.Ordinal)
        .Replace(";", "\\;", StringComparison.Ordinal)
        .Replace(",", "\\,", StringComparison.Ordinal)
        .Replace("\r", string.Empty, StringComparison.Ordinal)
        .Replace("\n", "\\n", StringComparison.Ordinal);

    private static string Unescape(string value)
    {
        var result = new StringBuilder(value.Length);
        for (var i = 0; i < value.Length; i++)
        {
            if (value[i] == '\\' && i + 1 < value.Length)
            {
                i++;
                result.Append(value[i] is 'n' or 'N' ? '\n' : value[i]);
            }
            else
            {
                result.Append(value[i]);
            }
        }

        return result.ToString();
    }

    private static Result<IcsImport> Fail(string code, string message) =>
        Result.Fail<IcsImport>(new DomainError(code, message));
}
