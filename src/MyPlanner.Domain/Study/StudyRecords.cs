using MyPlanner.Domain.Common;

namespace MyPlanner.Domain.Study;

public sealed record Semester : IDocument
{
    public required Guid Id { get; init; }

    public required string Title { get; init; }

    public required DateOnly Start { get; init; }

    public required DateOnly End { get; init; }

    /// <summary>Первая учебная неделя семестра — числитель (иначе знаменатель).</summary>
    public bool FirstWeekIsNumerator { get; init; } = true;

    public bool Contains(DateOnly date) => date >= Start && date <= End;

    /// <summary>Чётность считается по календарным неделям с понедельника, а не по семидневкам от даты начала.</summary>
    public bool IsNumeratorWeek(DateOnly date)
    {
        var weeks = (Monday(date).DayNumber - Monday(Start).DayNumber) / 7;
        return (weeks % 2 == 0) == FirstWeekIsNumerator;
    }

    public static Result<Semester> Create(string? title, DateOnly start, DateOnly end, bool firstWeekIsNumerator)
    {
        var name = StudyText.Required(title);
        if (name is null)
        {
            return Result.Fail<Semester>(new DomainError("semester.title", StudyText.TitleMessage));
        }

        if (end <= start || end.DayNumber - start.DayNumber > 366)
        {
            return Result.Fail<Semester>(new DomainError("semester.range", "Семестр должен заканчиваться позже начала и длиться не больше года."));
        }

        return Result.Ok(new Semester
        {
            Id = Guid.NewGuid(),
            Title = name,
            Start = start,
            End = end,
            FirstWeekIsNumerator = firstWeekIsNumerator,
        });
    }

    private static DateOnly Monday(DateOnly date) => date.AddDays(-(((int)date.DayOfWeek + 6) % 7));
}

public sealed record Subject : IDocument
{
    public required Guid Id { get; init; }

    public required Guid SemesterId { get; init; }

    public required string Title { get; init; }

    public string? Teacher { get; init; }

    public static Result<Subject> Create(Guid semesterId, string? title, string? teacher)
    {
        var name = StudyText.Required(title);
        return name is null
            ? Result.Fail<Subject>(new DomainError("subject.title", StudyText.TitleMessage))
            : Result.Ok(new Subject
            {
                Id = Guid.NewGuid(),
                SemesterId = semesterId,
                Title = name,
                Teacher = StudyText.Optional(teacher),
            });
    }
}

public enum WeekKind
{
    Every = 0,
    Numerator = 1,
    Denominator = 2,
}

/// <summary>Пара в недельном расписании.</summary>
public sealed record ClassSlot : IDocument
{
    public required Guid Id { get; init; }

    public required Guid SubjectId { get; init; }

    public required DayOfWeek Day { get; init; }

    public required TimeOnly Start { get; init; }

    public required TimeOnly End { get; init; }

    public WeekKind Week { get; init; }

    public string? Room { get; init; }

    public static Result<ClassSlot> Create(Guid subjectId, DayOfWeek day, TimeOnly start, TimeOnly end, WeekKind week, string? room) =>
        end <= start
            ? Result.Fail<ClassSlot>(new DomainError("class.range", "Окончание пары должно быть позже начала."))
            : Result.Ok(new ClassSlot
            {
                Id = Guid.NewGuid(),
                SubjectId = subjectId,
                Day = day,
                Start = start,
                End = end,
                Week = week,
                Room = StudyText.Optional(room),
            });
}

/// <summary>Замена или отмена пары на конкретную дату.</summary>
public sealed record ClassChange : IDocument
{
    public required Guid Id { get; init; }

    public required Guid SlotId { get; init; }

    public required DateOnly Date { get; init; }

    public bool IsCancelled { get; init; }

    public TimeOnly? Start { get; init; }

    public string? Room { get; init; }

    public string? Note { get; init; }

    public static Guid IdFor(Guid slotId, DateOnly date) =>
        StableId.From(FormattableString.Invariant($"class-change:{slotId:N}:{date.DayNumber}"));
}

public sealed record ClassOccurrence(
    Guid SlotId,
    string Subject,
    string? Teacher,
    DateOnly Date,
    TimeOnly Start,
    TimeOnly End,
    string? Room,
    bool IsCancelled,
    bool IsChanged,
    string? Note);

public static class Timetable
{
    public static IReadOnlyList<ClassOccurrence> On(
        DateOnly date,
        IEnumerable<Semester> semesters,
        IEnumerable<Subject> subjects,
        IEnumerable<ClassSlot> slots,
        IEnumerable<ClassChange> changes)
    {
        ArgumentNullException.ThrowIfNull(semesters);
        ArgumentNullException.ThrowIfNull(subjects);
        ArgumentNullException.ThrowIfNull(slots);
        ArgumentNullException.ThrowIfNull(changes);

        var active = semesters.Where(s => s.Contains(date)).ToDictionary(s => s.Id);
        var bySubject = subjects.Where(s => active.ContainsKey(s.SemesterId)).ToDictionary(s => s.Id);
        var today = changes.Where(c => c.Date == date).ToDictionary(c => c.SlotId);

        var result = new List<ClassOccurrence>();
        foreach (var slot in slots)
        {
            if (slot.Day != date.DayOfWeek || !bySubject.TryGetValue(slot.SubjectId, out var subject))
            {
                continue;
            }

            var numerator = active[subject.SemesterId].IsNumeratorWeek(date);
            if ((slot.Week == WeekKind.Numerator && !numerator) || (slot.Week == WeekKind.Denominator && numerator))
            {
                continue;
            }

            var change = today.GetValueOrDefault(slot.Id);
            var start = change?.Start ?? slot.Start;
            result.Add(new ClassOccurrence(
                slot.Id,
                subject.Title,
                subject.Teacher,
                date,
                start,
                start.Add(slot.End - slot.Start),
                change?.Room ?? slot.Room,
                change?.IsCancelled ?? false,
                change is not null,
                change?.Note));
        }

        return result.OrderBy(c => c.Start).ToArray();
    }
}

public enum StudyItemKind
{
    Exam = 0,
    Coursework = 1,
    IndependentWork = 2,
    Diploma = 3,
    Deadline = 4,
}

/// <summary>Экзамен, курсовая, СРС, этап диплома или другой дедлайн.</summary>
public sealed record StudyItem : IDocument
{
    public required Guid Id { get; init; }

    public required StudyItemKind Kind { get; init; }

    public required string Title { get; init; }

    public required DateOnly Due { get; init; }

    public Guid? SubjectId { get; init; }

    public bool IsDone { get; init; }

    public static Result<StudyItem> Create(StudyItemKind kind, string? title, DateOnly due, Guid? subjectId)
    {
        var name = StudyText.Required(title);
        return name is null
            ? Result.Fail<StudyItem>(new DomainError("study.title", StudyText.TitleMessage))
            : Result.Ok(new StudyItem { Id = Guid.NewGuid(), Kind = kind, Title = name, Due = due, SubjectId = subjectId });
    }
}

/// <summary>Запись дневника занятий, в том числе программированием.</summary>
public sealed record StudySession : IDocument
{
    public const int MaxMinutes = 24 * 60;

    public required Guid Id { get; init; }

    public required DateOnly Date { get; init; }

    public required string Topic { get; init; }

    public required int Minutes { get; init; }

    public bool IsProgramming { get; init; }

    public static Result<StudySession> Create(DateOnly date, string? topic, int minutes, bool isProgramming)
    {
        var name = StudyText.Required(topic);
        if (name is null)
        {
            return Result.Fail<StudySession>(new DomainError("study.topic", StudyText.TitleMessage));
        }

        return minutes is < 1 or > MaxMinutes
            ? Result.Fail<StudySession>(new DomainError("study.minutes", "Длительность: от 1 минуты до 24 часов."))
            : Result.Ok(new StudySession
            {
                Id = Guid.NewGuid(),
                Date = date,
                Topic = name,
                Minutes = minutes,
                IsProgramming = isProgramming,
            });
    }
}

/// <summary>Карточка интервального повторения по системе Лейтнера.</summary>
public sealed record Flashcard : IDocument
{
    public const int MaxTextLength = 1000;

    private static readonly int[] IntervalDays = [1, 2, 4, 7, 15, 30];

    public required Guid Id { get; init; }

    public required string Front { get; init; }

    public required string Back { get; init; }

    public int Box { get; init; }

    public required DateOnly DueOn { get; init; }

    public static Result<Flashcard> Create(string? front, string? back, DateOnly today)
    {
        var question = front?.Trim() ?? string.Empty;
        var answer = back?.Trim() ?? string.Empty;
        return question.Length is 0 or > MaxTextLength || answer.Length is 0 or > MaxTextLength
            ? Result.Fail<Flashcard>(new DomainError("card.text", $"Вопрос и ответ: от 1 до {MaxTextLength} символов."))
            : Result.Ok(new Flashcard { Id = Guid.NewGuid(), Front = question, Back = answer, DueOn = today });
    }

    /// <summary>Верный ответ увеличивает интервал, неверный возвращает карточку в начало.</summary>
    public Flashcard Review(bool remembered, DateOnly today)
    {
        var box = remembered ? Math.Min(Box + 1, IntervalDays.Length - 1) : 0;
        return this with { Box = box, DueOn = today.AddDays(IntervalDays[box]) };
    }
}

internal static class StudyText
{
    public const int MaxLength = 200;
    public const string TitleMessage = "Название: от 1 до 200 символов.";

    public static string? Required(string? value)
    {
        var trimmed = value?.Trim() ?? string.Empty;
        return trimmed.Length is 0 or > MaxLength ? null : trimmed;
    }

    public static string? Optional(string? value)
    {
        var trimmed = value?.Trim();
        return string.IsNullOrEmpty(trimmed) ? null : trimmed[..Math.Min(trimmed.Length, MaxLength)];
    }
}
