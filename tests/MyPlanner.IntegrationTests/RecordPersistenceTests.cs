using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using MyPlanner.Application;
using MyPlanner.Application.Planning;
using MyPlanner.Application.Records;
using MyPlanner.Domain.Goals;
using MyPlanner.Domain.Habits;
using MyPlanner.Domain.Notes;
using MyPlanner.Domain.Personal;
using MyPlanner.Domain.Planning;
using MyPlanner.Domain.Scheduling;
using MyPlanner.Domain.Sleep;
using MyPlanner.Infrastructure;
using MyPlanner.Infrastructure.Persistence;
using Xunit;

namespace MyPlanner.IntegrationTests;

public sealed class RecordPersistenceTests : IDisposable
{
    private static readonly DateOnly Today = new(2026, 12, 11);

    private readonly string _databasePath = Path.Combine(Path.GetTempPath(), $"myplanner-test-{Guid.NewGuid():N}.db");

    [Fact]
    public async Task Every_record_kind_survives_restart()
    {
        var calendarEvent = new CalendarEvent
        {
            Id = Guid.NewGuid(),
            Title = "Лекция",
            Start = new(2026, 12, 11, 9, 0, 0),
            End = new(2026, 12, 11, 10, 0, 0),
            Repeat = RecurrenceFrequency.Weekly,
        };
        var goal = Goal.Create("Спорт", GoalPeriod.Week, Today, 3, null).Value.AddProgress(1);
        var habit = Habit.Create("Чтение", false, [DayOfWeek.Friday], Today).Value.Toggle(Today, Today).Value.Pause(Today, "Поездка").Value;
        var note = Note.Create("Идея", "Работа", DateTimeOffset.UnixEpoch).Value;
        var journal = JournalEntry.For(Today) with { Mood = 4, Energy = 3, Summary = "Хороший день" };
        var sleep = SleepEntry.Create(Today, new(23, 0), new(7, 0)).Value;
        var template = new TaskTemplate { Id = Guid.NewGuid(), Title = "Уборка", Checklist = ["Пол"] };
        var preferences = new Preferences { WorkMinutes = 50, HiddenCards = ["goals"] };
        var plan = DayPlan.For(Today).ToggleTop(Guid.NewGuid()).Value;
        var ct = CancellationToken.None;

        await using (var first = await StartAppAsync())
        {
            var records = first.GetRequiredService<RecordService>();
            Assert.True((await records.SaveAsync(calendarEvent, ct)).IsSuccess);
            Assert.True((await records.SaveAsync(goal, ct)).IsSuccess);
            Assert.True((await records.SaveAsync(habit, ct)).IsSuccess);
            Assert.True((await records.SaveAsync(note, ct)).IsSuccess);
            Assert.True((await records.SaveAsync(journal, ct)).IsSuccess);
            Assert.True((await records.SaveAsync(sleep, ct)).IsSuccess);
            Assert.True((await records.SaveAsync(template, ct)).IsSuccess);
            Assert.True((await records.SaveAsync(preferences, ct)).IsSuccess);
            Assert.True((await records.SaveAsync(plan, ct)).IsSuccess);
        }

        await using var second = await StartAppAsync();
        var loaded = second.GetRequiredService<RecordService>();

        Assert.Equal(calendarEvent, Assert.Single((await loaded.ListAsync<CalendarEvent>(ct)).Value));
        Assert.Equal(goal, Assert.Single((await loaded.ListAsync<Goal>(ct)).Value));
        var loadedHabit = Assert.Single((await loaded.ListAsync<Habit>(ct)).Value);
        Assert.Equal(habit.Marks, loadedHabit.Marks);
        Assert.Equal(habit.Pauses, loadedHabit.Pauses);
        Assert.Equal(habit.Days, loadedHabit.Days);
        Assert.Equal(note, Assert.Single((await loaded.ListAsync<Note>(ct)).Value));
        Assert.Equal(journal, Assert.Single((await loaded.ListAsync<JournalEntry>(ct)).Value));
        Assert.Equal(sleep, Assert.Single((await loaded.ListAsync<SleepEntry>(ct)).Value));
        Assert.Equal(["Пол"], Assert.Single((await loaded.ListAsync<TaskTemplate>(ct)).Value).Checklist);
        var loadedPreferences = (await loaded.GetPreferencesAsync(ct)).Value;
        Assert.Equal(50, loadedPreferences.WorkMinutes);
        Assert.Equal(["goals"], loadedPreferences.HiddenCards);
        Assert.Equal(plan.TopTaskIds, Assert.Single((await loaded.ListAsync<DayPlan>(ct)).Value).TopTaskIds);
    }

    [Fact]
    public async Task Saving_twice_updates_and_delete_removes()
    {
        await using var app = await StartAppAsync();
        var records = app.GetRequiredService<RecordService>();
        var note = Note.Create("Черновик", null, DateTimeOffset.UnixEpoch).Value;

        await records.SaveAsync(note, CancellationToken.None);
        await records.ChangeAsync<Note>(note.Id, n => Domain.Common.Result.Ok(n with { IsPinned = true }), CancellationToken.None);

        Assert.True(Assert.Single((await records.ListAsync<Note>(CancellationToken.None)).Value).IsPinned);

        await records.DeleteAsync<Note>(note.Id, CancellationToken.None);

        Assert.Empty((await records.ListAsync<Note>(CancellationToken.None)).Value);
    }

    [Fact]
    public async Task Manual_time_and_category_are_stored_without_touching_the_running_timer()
    {
        await using var app = await StartAppAsync();
        var focus = app.GetRequiredService<FocusService>();
        var running = (await focus.StartAsync(null, 25, "Учёба", CancellationToken.None)).Value;

        Assert.True((await focus.AddManualAsync(null, FocusSession.BreakCategory, 15, CancellationToken.None)).IsSuccess);

        var history = (await focus.GetHistoryAsync(CancellationToken.None)).Value;
        Assert.Equal(2, history.Count);
        Assert.Equal("Учёба", history.Single(s => s.Id == running.Id).Category);
        Assert.Equal(running.Id, (await focus.GetActiveAsync(CancellationToken.None)).Value?.Id);
    }

    [Fact]
    public async Task Task_reminder_and_template_checklist_are_persisted()
    {
        await using var app = await StartAppAsync();
        var tasks = app.GetRequiredService<TaskService>();
        var template = new TaskTemplate { Id = Guid.NewGuid(), Title = "Уборка", Checklist = ["Пол", "Окна"] };

        var fromTemplate = (await tasks.CreateFromTemplateAsync(template, tasks.Today, CancellationToken.None)).Value;
        var updated = await tasks.UpdateAsync(
            fromTemplate.Id,
            fromTemplate.Details with { ReminderMinutesBefore = 60 },
            CancellationToken.None);

        Assert.True(updated.IsSuccess);
        var stored = Assert.Single((await tasks.GetAllAsync(CancellationToken.None)).Value);
        Assert.Equal(60, stored.Details.ReminderMinutesBefore);
        Assert.Equal(["Пол", "Окна"], stored.Checklist.Select(i => i.Title));
    }

    private async Task<ServiceProvider> StartAppAsync()
    {
        var provider = new ServiceCollection()
            .AddLogging()
            .AddApplication()
            .AddInfrastructure(_databasePath)
            .BuildServiceProvider();
        await provider.GetRequiredService<SchemaMigrator>().MigrateAsync(CancellationToken.None);
        return provider;
    }

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        File.Delete(_databasePath);
    }
}
