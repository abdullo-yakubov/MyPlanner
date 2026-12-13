using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using MyPlanner.Application;
using MyPlanner.Application.Planning;
using MyPlanner.Domain.Planning;
using MyPlanner.Infrastructure;
using MyPlanner.Infrastructure.Persistence;
using Xunit;

namespace MyPlanner.IntegrationTests;

public sealed class PlanningPersistenceTests : IDisposable
{
    private readonly string _databasePath = Path.Combine(Path.GetTempPath(), $"myplanner-test-{Guid.NewGuid():N}.db");

    [Fact]
    public async Task Task_with_all_fields_survives_restart()
    {
        Guid id;
        await using (var first = await StartAppAsync())
        {
            var tasks = first.GetRequiredService<TaskService>();
            var draft = new TaskDraft
            {
                Title = "Отчёт",
                Notes = "Черновик",
                Priority = PlanPriority.High,
                IsImportant = true,
                DueDate = new DateOnly(2026, 12, 31),
                DueTime = new TimeOnly(18, 30),
                EstimateMinutes = 45,
                Project = "Работа",
                Category = "Документы",
                Tags = ["срочно"],
                Recurrence = RecurrenceRule.Create(RecurrenceFrequency.Monthly, 2, fromCompletion: true).Value,
            };
            id = (await tasks.CreateAsync(draft, CancellationToken.None)).Value.Id;
            Assert.True((await tasks.AddChecklistItemAsync(id, "Собрать цифры", CancellationToken.None)).IsSuccess);
        }

        await using var second = await StartAppAsync();
        var loaded = await second.GetRequiredService<ITaskStore>().GetAsync(id, CancellationToken.None);

        Assert.NotNull(loaded);
        Assert.Equal("Отчёт", loaded.Details.Title);
        Assert.Equal(PlanPriority.High, loaded.Details.Priority);
        Assert.Equal(new TimeOnly(18, 30), loaded.Details.DueTime);
        Assert.Equal(["срочно"], loaded.Details.Tags);
        Assert.Equal(2, loaded.Details.Recurrence?.Interval);
        Assert.True(loaded.Details.Recurrence?.FromCompletion);
        Assert.Equal("Собрать цифры", Assert.Single(loaded.Checklist).Title);
    }

    [Fact]
    public async Task Undo_of_completion_removes_the_spawned_instance()
    {
        await using var app = await StartAppAsync();
        var tasks = app.GetRequiredService<TaskService>();
        var store = app.GetRequiredService<ITaskStore>();
        var draft = new TaskDraft
        {
            Title = "Зарядка",
            DueDate = tasks.Today,
            Recurrence = RecurrenceRule.Create(RecurrenceFrequency.Daily, 1, fromCompletion: false).Value,
        };
        var id = (await tasks.CreateAsync(draft, CancellationToken.None)).Value.Id;

        Assert.True((await tasks.CompleteAsync(id, CancellationToken.None)).IsSuccess);
        Assert.Equal(2, (await store.GetAllAsync(CancellationToken.None)).Count);

        Assert.True((await tasks.UndoAsync(CancellationToken.None)).IsSuccess);

        var restored = Assert.Single(await store.GetAllAsync(CancellationToken.None));
        Assert.Equal(PlanStatus.Todo, restored.Status);
        Assert.False(tasks.CanUndo);
    }

    [Fact]
    public async Task Permanent_delete_requires_the_trash()
    {
        await using var app = await StartAppAsync();
        var tasks = app.GetRequiredService<TaskService>();
        var id = (await tasks.CreateAsync(new TaskDraft { Title = "Черновик" }, CancellationToken.None)).Value.Id;

        var rejected = await tasks.DeletePermanentlyAsync(id, CancellationToken.None);
        await tasks.MoveToTrashAsync(id, CancellationToken.None);
        var deleted = await tasks.DeletePermanentlyAsync(id, CancellationToken.None);

        Assert.Equal("task.not_in_trash", rejected.Error.Code);
        Assert.True(deleted.IsSuccess);
        Assert.Empty(await app.GetRequiredService<ITaskStore>().GetAllAsync(CancellationToken.None));
    }

    [Fact]
    public async Task Active_focus_session_is_restored_and_blocks_a_second_timer()
    {
        Guid id;
        await using (var first = await StartAppAsync())
        {
            var started = await first.GetRequiredService<FocusService>()
                .StartAsync(null, FocusSession.PomodoroMinutes, CancellationToken.None);
            id = started.Value.Id;
        }

        await using var second = await StartAppAsync();
        var focus = second.GetRequiredService<FocusService>();

        Assert.Equal(id, (await focus.GetActiveAsync(CancellationToken.None)).Value?.Id);
        Assert.Equal("focus.already_active", (await focus.StartAsync(null, null, CancellationToken.None)).Error.Code);

        Assert.True((await focus.StopAsync(CancellationToken.None)).IsSuccess);
        Assert.True((await focus.StartAsync(null, null, CancellationToken.None)).IsSuccess);
    }

    [Fact]
    public async Task Database_itself_rejects_two_active_sessions()
    {
        await using var app = await StartAppAsync();
        var store = app.GetRequiredService<IFocusStore>();
        var now = DateTimeOffset.UtcNow;
        await store.SaveAsync(FocusSession.Start(null, null, now).Value, CancellationToken.None);

        await Assert.ThrowsAnyAsync<Exception>(
            () => store.SaveAsync(FocusSession.Start(null, null, now).Value, CancellationToken.None));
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
