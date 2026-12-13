using MyPlanner.Domain.Common;

namespace MyPlanner.Domain.Career;

public enum ApplicationStage
{
    Interested = 0,
    Applied = 1,
    Screening = 2,
    Interview = 3,
    Offer = 4,
    Accepted = 5,
    Rejected = 6,
}

public sealed record StageChange(ApplicationStage Stage, DateOnly On);

/// <summary>Отклик на вакансию: компания, должность, этап, контакт и следующий шаг.</summary>
public sealed record JobApplication : IDocument
{
    public const int MaxTextLength = 200;
    public const int MaxNotesLength = 4000;

    public required Guid Id { get; init; }

    public required string Company { get; init; }

    public required string Position { get; init; }

    public ApplicationStage Stage { get; init; }

    public IReadOnlyList<StageChange> History { get; init; } = [];

    public string? Contact { get; init; }

    public string? VacancyUrl { get; init; }

    public string? NextStep { get; init; }

    public DateOnly? FollowUpOn { get; init; }

    public string? PreparationNotes { get; init; }

    public bool IsClosed => Stage is ApplicationStage.Accepted or ApplicationStage.Rejected;

    public static Result<JobApplication> Create(string? company, string? position, DateOnly today)
    {
        var name = company?.Trim() ?? string.Empty;
        var role = position?.Trim() ?? string.Empty;
        return name.Length is 0 or > MaxTextLength || role.Length is 0 or > MaxTextLength
            ? Result.Fail<JobApplication>(new DomainError("career.required", "Укажите компанию и должность."))
            : Result.Ok(new JobApplication
            {
                Id = Guid.NewGuid(),
                Company = name,
                Position = role,
                History = [new StageChange(ApplicationStage.Interested, today)],
            });
    }

    public JobApplication MoveTo(ApplicationStage stage, DateOnly today) =>
        stage == Stage ? this : this with { Stage = stage, History = [.. History, new StageChange(stage, today)] };

    public Result<JobApplication> Edit(string? contact, string? url, string? nextStep, DateOnly? followUpOn, string? notes)
    {
        var link = Clean(url);
        if (link is not null && !Links.IsWebAddress(link))
        {
            return Result.Fail<JobApplication>(new DomainError("career.url", "Ссылка должна начинаться с https://."));
        }

        var preparation = Clean(notes);
        if (preparation?.Length > MaxNotesLength)
        {
            return Result.Fail<JobApplication>(new DomainError("career.notes", $"Заметки — не длиннее {MaxNotesLength} символов."));
        }

        return Result.Ok(this with
        {
            Contact = Clean(contact),
            VacancyUrl = link,
            NextStep = Clean(nextStep),
            FollowUpOn = followUpOn,
            PreparationNotes = preparation,
        });
    }

    private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}

public enum ProjectStage
{
    Idea = 0,
    Design = 1,
    Development = 2,
    Testing = 3,
    Released = 4,
    Paused = 5,
}

/// <summary>Личный IT-проект. GitHub — только ссылка: API и токен для этого не нужны.</summary>
public sealed record ItProject : IDocument
{
    public required Guid Id { get; init; }

    public required string Title { get; init; }

    public ProjectStage Stage { get; init; }

    public int ProgressPercent { get; init; }

    public string? GitHubUrl { get; init; }

    public DateOnly? Deadline { get; init; }

    public static Result<ItProject> Create(string? title, string? gitHubUrl, DateOnly? deadline)
    {
        var name = title?.Trim() ?? string.Empty;
        if (name.Length is 0 or > JobApplication.MaxTextLength)
        {
            return Result.Fail<ItProject>(new DomainError("project.title", "Название проекта: от 1 до 200 символов."));
        }

        var link = string.IsNullOrWhiteSpace(gitHubUrl) ? null : gitHubUrl.Trim();
        if (link is not null && !Links.IsGitHub(link))
        {
            return Result.Fail<ItProject>(new DomainError("project.url", "Ссылка должна начинаться с https://github.com/."));
        }

        return Result.Ok(new ItProject { Id = Guid.NewGuid(), Title = name, GitHubUrl = link, Deadline = deadline });
    }

    public ItProject WithProgress(int percent) => this with { ProgressPercent = Math.Clamp(percent, 0, 100) };
}

public static class Links
{
    public static bool IsWebAddress(string value) =>
        Uri.TryCreate(value, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps;

    public static bool IsGitHub(string value) =>
        Uri.TryCreate(value, UriKind.Absolute, out var uri)
        && uri.Scheme == Uri.UriSchemeHttps
        && string.Equals(uri.Host, "github.com", StringComparison.OrdinalIgnoreCase);
}
