using MyPlanner.Domain.Common;
using MyPlanner.Domain.Planning;

namespace MyPlanner.Domain.Notes;

public sealed record Note : IDocument
{
    public const int MaxLength = 10_000;

    public required Guid Id { get; init; }

    public required string Text { get; init; }

    public string? Category { get; init; }

    public bool IsPinned { get; init; }

    public bool IsArchived { get; init; }

    public required DateTimeOffset UpdatedAtUtc { get; init; }

    /// <summary>Первая строка заметки, пригодная для названия задачи или цели.</summary>
    public string Title
    {
        get
        {
            var line = Text.Split('\n', 2)[0].Trim();
            return line.Length > TaskDraft.MaxTitleLength ? line[..TaskDraft.MaxTitleLength] : line;
        }
    }

    public static Result<Note> Create(string? text, string? category, DateTimeOffset nowUtc)
    {
        var trimmed = text?.Trim() ?? string.Empty;
        if (trimmed.Length is 0 or > MaxLength)
        {
            return Result.Fail<Note>(new DomainError("note.text", $"Заметка: от 1 до {MaxLength} символов."));
        }

        var label = string.IsNullOrWhiteSpace(category) ? null : category.Trim();
        if (label?.Length > TaskDraft.MaxLabelLength)
        {
            return Result.Fail<Note>(new DomainError("note.category", $"Категория не длиннее {TaskDraft.MaxLabelLength} символов."));
        }

        return Result.Ok(new Note { Id = Guid.NewGuid(), Text = trimmed, Category = label, UpdatedAtUtc = nowUtc });
    }

    public TaskDraft ToTaskDraft() => new()
    {
        Title = Title,
        Notes = Text.Length > TaskDraft.MaxNotesLength ? Text[..TaskDraft.MaxNotesLength] : Text,
        Category = Category,
    };

    /// <summary>Закреплённые сверху, затем недавно изменённые.</summary>
    public static IReadOnlyList<Note> Filter(IEnumerable<Note> notes, string? search, string? category, bool archived) =>
        notes.Where(n => n.IsArchived == archived)
            .Where(n => string.IsNullOrWhiteSpace(search) || n.Text.Contains(search.Trim(), StringComparison.OrdinalIgnoreCase))
            .Where(n => string.IsNullOrEmpty(category) || string.Equals(n.Category, category, StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(n => n.IsPinned)
            .ThenByDescending(n => n.UpdatedAtUtc)
            .ToArray();
}

/// <summary>Дневник дня. Одна запись на дату.</summary>
public sealed record JournalEntry : IDocument
{
    public const int MaxLength = 4000;

    public required Guid Id { get; init; }

    public required DateOnly Date { get; init; }

    /// <summary>Настроение от 1 до 5.</summary>
    public int? Mood { get; init; }

    /// <summary>Энергия от 1 до 5.</summary>
    public int? Energy { get; init; }

    public string? Summary { get; init; }

    public string? Reflection { get; init; }

    public static JournalEntry For(DateOnly date) => new() { Id = StableId.ForDate(date), Date = date };

    public Result<JournalEntry> Validate()
    {
        if (Mood is < 1 or > 5 || Energy is < 1 or > 5)
        {
            return Result.Fail<JournalEntry>(new DomainError("journal.scale", "Оценка должна быть от 1 до 5."));
        }

        if (Summary?.Length > MaxLength || Reflection?.Length > MaxLength)
        {
            return Result.Fail<JournalEntry>(new DomainError("journal.too_long", $"Не больше {MaxLength} символов."));
        }

        return Result.Ok(this);
    }
}
