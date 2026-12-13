using MyPlanner.Domain.Common;

namespace MyPlanner.Domain.Analytics;

/// <summary>
/// Настройки аналитики. Индекс продуктивности необязателен и по умолчанию выключен.
/// Религиозные действия в индекс не входят: для них нет ни веса, ни источника данных.
/// </summary>
public sealed record AnalyticsSettings : IDocument
{
    public static readonly Guid SingleId = StableId.From("analytics-settings");

    public Guid Id { get; init; } = SingleId;

    public bool ShowIndex { get; init; }

    public int TaskWeight { get; init; } = 40;

    public int FocusWeight { get; init; } = 30;

    public int HabitWeight { get; init; } = 30;

    /// <summary>Ориентир фокуса на один день, минуты.</summary>
    public int FocusGoalMinutesPerDay { get; init; } = 120;

    /// <summary>Привычки, исключённые из индекса (например, личные).</summary>
    public IReadOnlyList<Guid> ExcludedHabitIds { get; init; } = [];

    public Result<AnalyticsSettings> Validate()
    {
        if (TaskWeight < 0 || FocusWeight < 0 || HabitWeight < 0 || TaskWeight + FocusWeight + HabitWeight == 0)
        {
            return Result.Fail<AnalyticsSettings>(new DomainError("analytics.weights", "Веса не могут быть отрицательными, хотя бы один должен быть больше нуля."));
        }

        return FocusGoalMinutesPerDay is < 15 or > 960
            ? Result.Fail<AnalyticsSettings>(new DomainError("analytics.focus_goal", "Ориентир фокуса: от 15 минут до 16 часов в день."))
            : Result.Ok(this);
    }
}
