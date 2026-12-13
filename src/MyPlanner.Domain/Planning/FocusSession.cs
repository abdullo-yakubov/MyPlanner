using MyPlanner.Domain.Common;

namespace MyPlanner.Domain.Planning;

/// <summary>
/// Сессия фокуса. Время считается по сохранённым отметкам, а не по тикам интерфейса,
/// поэтому сессия корректно восстанавливается после перезапуска приложения.
/// </summary>
public sealed record FocusSession
{
    public const int PomodoroMinutes = 25;
    public const int MaxPlannedMinutes = 480;

    public required Guid Id { get; init; }

    public Guid? TaskId { get; init; }

    /// <summary>Запланированная длительность. null — свободный секундомер.</summary>
    public int? PlannedMinutes { get; init; }

    public required DateTimeOffset StartedAtUtc { get; init; }

    public DateTimeOffset? PausedAtUtc { get; init; }

    public TimeSpan PausedTotal { get; init; }

    public DateTimeOffset? EndedAtUtc { get; init; }

    /// <summary>Вид деятельности. Отдых — такая же категория, он не считается потерянным временем.</summary>
    public string? Category { get; init; }

    public const string BreakCategory = "Отдых";

    /// <summary>Запись времени, добавленная вручную.</summary>
    public static Result<FocusSession> Manual(Guid? taskId, string? category, int minutes, DateTimeOffset endedAtUtc) =>
        minutes is < 1 or > MaxPlannedMinutes
            ? Fail("focus.duration.range", $"Длительность должна быть от 1 до {MaxPlannedMinutes} минут.")
            : Result.Ok(new FocusSession
            {
                Id = Guid.NewGuid(),
                TaskId = taskId,
                Category = string.IsNullOrWhiteSpace(category) ? null : category.Trim(),
                StartedAtUtc = endedAtUtc.AddMinutes(-minutes),
                EndedAtUtc = endedAtUtc,
            });

    public bool IsActive => EndedAtUtc is null;

    public bool IsPaused => IsActive && PausedAtUtc is not null;

    public static Result<FocusSession> Start(Guid? taskId, int? plannedMinutes, DateTimeOffset nowUtc)
    {
        if (plannedMinutes is < 1 or > MaxPlannedMinutes)
        {
            return Fail("focus.duration.range", $"Длительность должна быть от 1 до {MaxPlannedMinutes} минут.");
        }

        return Result.Ok(new FocusSession
        {
            Id = Guid.NewGuid(),
            TaskId = taskId,
            PlannedMinutes = plannedMinutes,
            StartedAtUtc = nowUtc,
        });
    }

    public Result<FocusSession> Pause(DateTimeOffset nowUtc) =>
        !IsActive || IsPaused
            ? Fail("focus.not_running", "Таймер не запущен.")
            : Result.Ok(this with { PausedAtUtc = nowUtc });

    public Result<FocusSession> Resume(DateTimeOffset nowUtc) =>
        PausedAtUtc is not { } pausedAt || !IsActive
            ? Fail("focus.not_paused", "Таймер не на паузе.")
            : Result.Ok(this with { PausedAtUtc = null, PausedTotal = PausedTotal + NotNegative(nowUtc - pausedAt) });

    public Result<FocusSession> Stop(DateTimeOffset nowUtc)
    {
        if (!IsActive)
        {
            return Fail("focus.already_stopped", "Сессия уже завершена.");
        }

        var paused = PausedAtUtc is { } pausedAt ? PausedTotal + NotNegative(nowUtc - pausedAt) : PausedTotal;
        return Result.Ok(this with { EndedAtUtc = nowUtc, PausedAtUtc = null, PausedTotal = paused });
    }

    /// <summary>Чистое время фокуса без пауз. Перевод часов назад не даёт отрицательного значения.</summary>
    public TimeSpan Elapsed(DateTimeOffset nowUtc)
    {
        var until = EndedAtUtc ?? PausedAtUtc ?? nowUtc;
        return NotNegative(until - StartedAtUtc - PausedTotal);
    }

    public TimeSpan? Remaining(DateTimeOffset nowUtc) =>
        PlannedMinutes is { } minutes ? NotNegative(TimeSpan.FromMinutes(minutes) - Elapsed(nowUtc)) : null;

    private static TimeSpan NotNegative(TimeSpan value) => value < TimeSpan.Zero ? TimeSpan.Zero : value;

    private static Result<FocusSession> Fail(string code, string message) =>
        Result.Fail<FocusSession>(new DomainError(code, message));
}
