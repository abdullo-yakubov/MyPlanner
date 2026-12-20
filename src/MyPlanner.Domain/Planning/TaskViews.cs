namespace MyPlanner.Domain.Planning;

public enum TaskView
{
    Inbox = 0,
    Today = 1,
    Upcoming = 2,
    Completed = 3,
    AllActive = 4,
    Archive = 5,
    Trash = 6,
}

public enum TaskSort
{
    DueDate = 0,
    Priority = 1,
    Created = 2,
    Title = 3,
}

public enum EisenhowerQuadrant
{
    DoFirst = 0,
    Schedule = 1,
    Delegate = 2,
    Eliminate = 3,
}

/// <summary>Прогресс дня: выполнено сегодня из выполненных и открытых со сроком до сегодня.</summary>
public readonly record struct DayProgress(int Done, int Total);

public sealed record TaskQuery(
    TaskView View,
    string? Search = null,
    string? Project = null,
    string? Tag = null,
    PlanPriority MinPriority = PlanPriority.None,
    TaskSort Sort = TaskSort.DueDate);

/// <summary>Правила отбора задач для экранов. «Сегодня» включает просроченные.</summary>
public static class TaskViews
{
    public static bool IsInView(PlanTask task, TaskView view, DateOnly today)
    {
        ArgumentNullException.ThrowIfNull(task);

        if (task.IsDeleted)
        {
            return view == TaskView.Trash;
        }

        if (task.IsArchived)
        {
            return view == TaskView.Archive;
        }

        var done = task.Status == PlanStatus.Done;
        var due = task.Details.DueDate;
        return view switch
        {
            TaskView.Inbox => !done && due is null && task.Details.Project is null,
            TaskView.Today => !done && due <= today,
            TaskView.Upcoming => !done && due > today,
            TaskView.Completed => done,
            TaskView.AllActive => !done,
            _ => false,
        };
    }

    /// <summary>Единый расчёт для экрана «Сегодня» и виджета. <paramref name="localDate"/> переводит UTC в локальную дату.</summary>
    public static DayProgress Progress(IEnumerable<PlanTask> tasks, DateOnly today, Func<DateTimeOffset, DateOnly> localDate)
    {
        ArgumentNullException.ThrowIfNull(tasks);
        ArgumentNullException.ThrowIfNull(localDate);

        var done = 0;
        var open = 0;
        foreach (var task in tasks)
        {
            if (!task.IsDeleted && task.CompletedAtUtc is { } completed && localDate(completed) == today)
            {
                done++;
            }
            else if (IsInView(task, TaskView.AllActive, today) && task.Details.DueDate <= today)
            {
                open++;
            }
        }

        return new DayProgress(done, done + open);
    }

    public static bool IsOverdue(PlanTask task, DateOnly today)
    {
        ArgumentNullException.ThrowIfNull(task);
        return IsInView(task, TaskView.Today, today) && task.Details.DueDate < today;
    }

    public static IReadOnlyList<PlanTask> Apply(IEnumerable<PlanTask> tasks, TaskQuery query, DateOnly today)
    {
        ArgumentNullException.ThrowIfNull(tasks);
        ArgumentNullException.ThrowIfNull(query);

        var filtered = tasks.Where(task => IsInView(task, query.View, today));

        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var search = query.Search.Trim();
            filtered = filtered.Where(task =>
                task.Details.Title.Contains(search, StringComparison.OrdinalIgnoreCase)
                || task.Details.Notes?.Contains(search, StringComparison.OrdinalIgnoreCase) == true);
        }

        if (query.Project is not null)
        {
            filtered = filtered.Where(task => string.Equals(task.Details.Project, query.Project, StringComparison.OrdinalIgnoreCase));
        }

        if (query.Tag is not null)
        {
            filtered = filtered.Where(task => task.Details.Tags.Contains(query.Tag, StringComparer.OrdinalIgnoreCase));
        }

        filtered = filtered.Where(task => task.Details.Priority >= query.MinPriority);

        var ordered = query.Sort switch
        {
            TaskSort.Priority => filtered.OrderByDescending(t => t.Details.Priority).ThenBy(t => t.Details.DueDate ?? DateOnly.MaxValue),
            TaskSort.Created => filtered.OrderByDescending(t => t.CreatedAtUtc),
            TaskSort.Title => filtered.OrderBy(t => t.Details.Title, StringComparer.CurrentCultureIgnoreCase),
            _ => filtered
                .OrderBy(t => t.Details.DueDate ?? DateOnly.MaxValue)
                .ThenBy(t => t.Details.DueTime ?? TimeOnly.MaxValue)
                .ThenByDescending(t => t.Details.Priority),
        };

        return ordered.ThenBy(t => t.CreatedAtUtc).ToArray();
    }

    /// <summary>Матрица Эйзенхауэра. Срочная — срок сегодня, завтра или уже прошёл. Важная — отмечена или с высоким приоритетом.</summary>
    public static EisenhowerQuadrant Quadrant(PlanTask task, DateOnly today)
    {
        ArgumentNullException.ThrowIfNull(task);

        var urgent = task.Details.DueDate <= today.AddDays(1);
        var important = task.Details.IsImportant || task.Details.Priority == PlanPriority.High;
        return (important, urgent) switch
        {
            (true, true) => EisenhowerQuadrant.DoFirst,
            (true, false) => EisenhowerQuadrant.Schedule,
            (false, true) => EisenhowerQuadrant.Delegate,
            _ => EisenhowerQuadrant.Eliminate,
        };
    }
}
