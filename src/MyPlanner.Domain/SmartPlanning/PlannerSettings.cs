using MyPlanner.Domain.Common;

namespace MyPlanner.Domain.SmartPlanning;

/// <summary>Настраиваемый период отдыха: в это время задачи не предлагаются.</summary>
public sealed record RestPeriod(string Title, TimeOnly Start, int Minutes);

/// <summary>Настройки предложения плана дня. Одна запись.</summary>
public sealed record PlannerSettings : IDocument
{
    public static readonly Guid SingleId = StableId.From("planner-settings");

    public Guid Id { get; init; } = SingleId;

    public TimeOnly DayStart { get; init; } = new(8, 0);

    public TimeOnly DayEnd { get; init; } = new(22, 0);

    /// <summary>Пауза между предложенными блоками.</summary>
    public int BreakMinutes { get; init; } = 10;

    /// <summary>Сколько минут от начала намаза не предлагать задачи.</summary>
    public int PrayerBufferMinutes { get; init; } = 25;

    /// <summary>Длительность задачи без оценки, минуты. Предложение об этом предупреждает.</summary>
    public int DefaultEstimateMinutes { get; init; } = 30;

    public IReadOnlyList<RestPeriod> RestPeriods { get; init; } = [new("Обед", new TimeOnly(13, 0), 60)];

    public Result<PlannerSettings> Validate()
    {
        if (DayEnd <= DayStart)
        {
            return Fail("planner.day", "Конец дня должен быть позже начала.");
        }

        if (BreakMinutes is < 0 or > 120 || PrayerBufferMinutes is < 0 or > 120 || DefaultEstimateMinutes is < 5 or > 480)
        {
            return Fail("planner.range", "Пауза и время намаза: до 120 минут, оценка задачи: 5–480 минут.");
        }

        return RestPeriods.Any(r => r.Minutes is < 5 or > 480 || string.IsNullOrWhiteSpace(r.Title))
            ? Fail("planner.rest", "Период отдыха: название и длительность 5–480 минут.")
            : Result.Ok(this);
    }

    private static Result<PlannerSettings> Fail(string code, string message) =>
        Result.Fail<PlannerSettings>(new DomainError(code, message));
}
