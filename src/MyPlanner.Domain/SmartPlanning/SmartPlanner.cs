using MyPlanner.Domain.Planning;
using MyPlanner.Domain.Scheduling;

namespace MyPlanner.Domain.SmartPlanning;

public sealed record PlannerInput(
    DateOnly Date,
    DateTime NotBefore,
    IReadOnlyList<PlanTask> Tasks,
    IReadOnlyList<Occurrence> Busy,
    IReadOnlySet<Guid> AlreadyPlanned,
    TimeOnly Bedtime,
    int WindDownMinutes,
    PlannerSettings Settings);

public sealed record ProposedBlock(Guid TaskId, string Title, DateTime Start, DateTime End, string Reason, bool UsedDefaultEstimate);

public sealed record Unplaced(Guid TaskId, string Title, string Reason);

public sealed record PlanProposal(
    IReadOnlyList<ProposedBlock> Blocks,
    IReadOnlyList<Unplaced> Unplaced,
    IReadOnlyList<string> Warnings,
    int FreeMinutes);

/// <summary>
/// Предлагает расположение задач в свободных окнах дня. Ничего не сохраняет, не переносит и не удаляет:
/// решение принимает пользователь, а подтверждённые блоки создаются отдельными событиями.
/// Занятое время: события, пары, намаз, периоды отдыха, время после подготовки ко сну.
/// </summary>
public static class SmartPlanner
{
    public const int MaxBlocks = 12;
    private const int MinimumSlotMinutes = 15;

    public static PlanProposal Propose(PlannerInput input)
    {
        ArgumentNullException.ThrowIfNull(input);

        var settings = input.Settings;
        var busy = input.Busy.Concat(RestOccurrences(input)).ToList();
        var dayEnd = EffectiveDayEnd(input);
        var slots = Schedule
            .FreeSlots(busy, input.Date, settings.DayStart, dayEnd, MinimumSlotMinutes)
            .Select(s => (Start: s.Start < input.NotBefore ? input.NotBefore : s.Start, s.End))
            .Where(s => (s.End - s.Start).TotalMinutes >= MinimumSlotMinutes)
            .ToList();
        var freeMinutes = slots.Sum(s => (int)(s.End - s.Start).TotalMinutes);

        var candidates = input.Tasks
            .Where(t => !t.IsDeleted && !t.IsArchived && t.Status != PlanStatus.Done && !input.AlreadyPlanned.Contains(t.Id))
            .OrderBy(t => Tier(t, input.Date))
            .ThenBy(Rank)
            .ThenBy(t => t.Details.DueDate ?? DateOnly.MaxValue)
            .ThenBy(t => t.Details.Title, StringComparer.CurrentCulture)
            .ToArray();

        var blocks = new List<ProposedBlock>();
        var unplaced = new List<Unplaced>();
        foreach (var task in candidates)
        {
            var estimate = task.Details.EstimateMinutes ?? settings.DefaultEstimateMinutes;
            var index = blocks.Count >= MaxBlocks
                ? -1
                : slots.FindIndex(s => (s.End - s.Start).TotalMinutes >= estimate);
            if (index < 0)
            {
                if (IsUrgent(task, input.Date))
                {
                    unplaced.Add(new Unplaced(task.Id, task.Details.Title, blocks.Count >= MaxBlocks
                        ? "Достигнут предел блоков на день."
                        : "Нет окна подходящей длины."));
                }

                continue;
            }

            var slot = slots[index];
            var end = slot.Start.AddMinutes(estimate);
            blocks.Add(new ProposedBlock(task.Id, task.Details.Title, slot.Start, end, Reason(task, input.Date), task.Details.EstimateMinutes is null));
            slots[index] = (end.AddMinutes(settings.BreakMinutes), slot.End);
            if ((slots[index].End - slots[index].Start).TotalMinutes < MinimumSlotMinutes)
            {
                slots.RemoveAt(index);
            }
        }

        return new PlanProposal(blocks, unplaced, Warnings(input, candidates, freeMinutes, blocks), freeMinutes);
    }

    private static List<string> Warnings(
        PlannerInput input,
        PlanTask[] candidates,
        int freeMinutes,
        List<ProposedBlock> blocks)
    {
        var warnings = new List<string>();
        var defaultEstimate = input.Settings.DefaultEstimateMinutes;
        var urgent = candidates.Where(t => IsUrgent(t, input.Date)).ToArray();
        var needed = urgent.Sum(t => t.Details.EstimateMinutes ?? defaultEstimate);
        if (needed > freeMinutes)
        {
            warnings.Add($"Перегрузка: срочным задачам нужно около {needed} мин, свободно {freeMinutes} мин. Решите, что перенести — приложение само ничего не переносит.");
        }

        if (blocks.Any(b => b.UsedDefaultEstimate))
        {
            warnings.Add($"У части задач нет оценки длительности: взято {defaultEstimate} мин.");
        }

        if (urgent.Any(t => t.Details.DueDate < input.Date))
        {
            warnings.Add("Есть просроченные задачи.");
        }

        return warnings;
    }

    private static IEnumerable<Occurrence> RestOccurrences(PlannerInput input) =>
        input.Settings.RestPeriods.Select(r =>
        {
            var start = input.Date.ToDateTime(r.Start);
            return new Occurrence(Guid.Empty, r.Title, start, start.AddMinutes(r.Minutes));
        });

    /// <summary>День заканчивается раньше отбоя на время подготовки ко сну, если отбой приходится на этот вечер.</summary>
    private static TimeOnly EffectiveDayEnd(PlannerInput input)
    {
        var settings = input.Settings;
        if (input.Bedtime <= settings.DayStart)
        {
            return settings.DayEnd;
        }

        var limit = input.Bedtime.AddMinutes(-input.WindDownMinutes);
        return limit > settings.DayStart && limit < settings.DayEnd ? limit : settings.DayEnd;
    }

    private static bool IsUrgent(PlanTask task, DateOnly date) =>
        task.Details.DueDate is { } due && due <= date
        || task.Details.Priority == PlanPriority.High;

    /// <summary>Меньше — раньше: просрочено и срок сегодня, затем важное и высокий приоритет, затем остальное.</summary>
    private static int Tier(PlanTask task, DateOnly date)
    {
        var details = task.Details;
        if (details.DueDate is { } due && due <= date)
        {
            return 0;
        }

        return details.IsImportant || details.Priority == PlanPriority.High ? 1 : 2;
    }

    /// <summary>Порядок внутри группы: приоритет с поправкой на важность. Ближайший срок сравнивается следующим.</summary>
    private static int Rank(PlanTask task)
    {
        var details = task.Details;
        var rank = details.Priority switch
        {
            PlanPriority.High => 0,
            PlanPriority.Medium => 3,
            PlanPriority.Low => 6,
            _ => 8,
        };
        return details.IsImportant ? rank - 5 : rank;
    }

    private static string Reason(PlanTask task, DateOnly date)
    {
        var details = task.Details;
        if (details.DueDate is { } due && due < date)
        {
            return "просрочена";
        }

        if (details.DueDate == date)
        {
            return "срок сегодня";
        }

        if (details.Priority == PlanPriority.High || details.IsImportant)
        {
            return "высокая важность";
        }

        return details.DueDate is not null ? "срок приближается" : "есть свободное время";
    }
}
