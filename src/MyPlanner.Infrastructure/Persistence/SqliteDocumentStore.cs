using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using MyPlanner.Application.Records;
using MyPlanner.Domain.Analytics;
using MyPlanner.Domain.Career;
using MyPlanner.Domain.Common;
using MyPlanner.Domain.Finance;
using MyPlanner.Domain.Fitness;
using MyPlanner.Domain.Goals;
using MyPlanner.Domain.Habits;
using MyPlanner.Domain.Notes;
using MyPlanner.Domain.Notifications;
using MyPlanner.Domain.People;
using MyPlanner.Domain.Personal;
using MyPlanner.Domain.Planning;
using MyPlanner.Domain.Scheduling;
using MyPlanner.Domain.Sleep;
using MyPlanner.Domain.SmartPlanning;
using MyPlanner.Domain.Study;
using MyPlanner.Domain.Worship;

namespace MyPlanner.Infrastructure.Persistence;

public sealed class DocumentRow
{
    public string Kind { get; set; } = string.Empty;

    public Guid Id { get; set; }

    public string Document { get; set; } = string.Empty;

    public DateTimeOffset UpdatedAtUtc { get; set; }
}

public sealed class SqliteDocumentStore(IDbContextFactory<AppDbContext> contextFactory, TimeProvider timeProvider)
    : IDocumentStore
{
    // Имя вида сохраняется в базе, поэтому не зависит от имени класса и не меняется.
    private static readonly Dictionary<Type, string> Kinds = new()
    {
        [typeof(CalendarEvent)] = "event",
        [typeof(Goal)] = "goal",
        [typeof(Habit)] = "habit",
        [typeof(Note)] = "note",
        [typeof(JournalEntry)] = "journal",
        [typeof(SleepEntry)] = "sleep",
        [typeof(TaskTemplate)] = "task-template",
        [typeof(Preferences)] = "preferences",
        [typeof(DayPlan)] = "day-plan",
        [typeof(Account)] = "account",
        [typeof(Category)] = "category",
        [typeof(Transaction)] = "transaction",
        [typeof(Debt)] = "debt",
        [typeof(SavingsGoal)] = "savings-goal",
        [typeof(Budget)] = "budget",
        [typeof(RecurringPayment)] = "recurring-payment",
        [typeof(FinanceSettings)] = "finance-settings",
        [typeof(Exercise)] = "exercise",
        [typeof(WorkoutPlan)] = "workout-plan",
        [typeof(Workout)] = "workout",
        [typeof(BodyWeight)] = "body-weight",
        [typeof(WellnessEntry)] = "wellness",
        [typeof(FitnessSettings)] = "fitness-settings",
        [typeof(AnalyticsSettings)] = "analytics-settings",
        [typeof(PlannerSettings)] = "planner-settings",
        [typeof(ConnectedPreferences)] = "connected-preferences",
        [typeof(PrayerOverride)] = "prayer-override",
        [typeof(PrayerLog)] = "prayer-log",
        [typeof(RamadanPlan)] = "ramadan",
        [typeof(DhikrCounter)] = "dhikr",
        [typeof(Semester)] = "semester",
        [typeof(Subject)] = "subject",
        [typeof(ClassSlot)] = "class-slot",
        [typeof(ClassChange)] = "class-change",
        [typeof(StudyItem)] = "study-item",
        [typeof(StudySession)] = "study-session",
        [typeof(Flashcard)] = "flashcard",
        [typeof(JobApplication)] = "job-application",
        [typeof(ItProject)] = "it-project",
        [typeof(Person)] = "person",
        [typeof(NotificationPreferences)] = "notification-preferences",
        [typeof(NotificationRecord)] = "notification-record",
        [typeof(DevicePreferences)] = "device-preferences",
    };

    public async Task<IReadOnlyList<T>> ListAsync<T>(CancellationToken cancellationToken)
        where T : class, IDocument
    {
        var kind = Kinds[typeof(T)];
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        var rows = await context.Documents
            .AsNoTracking()
            .Where(x => x.Kind == kind)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        return rows
            .Select(row => JsonSerializer.Deserialize<T>(row.Document)
                ?? throw new InvalidDataException("В базе сохранён пустой документ."))
            .ToArray();
    }

    public async Task SaveAsync<T>(IReadOnlyList<T> documents, CancellationToken cancellationToken)
        where T : class, IDocument
    {
        ArgumentNullException.ThrowIfNull(documents);
        var kind = Kinds[typeof(T)];

        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        foreach (var document in documents)
        {
            var row = await context.Documents.FindAsync([kind, document.Id], cancellationToken).ConfigureAwait(false);
            if (row is null)
            {
                row = new DocumentRow { Kind = kind, Id = document.Id };
                context.Documents.Add(row);
            }

            row.Document = JsonSerializer.Serialize(document);
            row.UpdatedAtUtc = timeProvider.GetUtcNow();
        }

        await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task DeleteAsync<T>(Guid id, CancellationToken cancellationToken)
        where T : class, IDocument
    {
        var kind = Kinds[typeof(T)];
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        var row = await context.Documents.FindAsync([kind, id], cancellationToken).ConfigureAwait(false);
        if (row is not null)
        {
            context.Documents.Remove(row);
            await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }
    }
}
