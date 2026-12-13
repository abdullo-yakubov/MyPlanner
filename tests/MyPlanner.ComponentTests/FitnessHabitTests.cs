using Bunit;
using Microsoft.Extensions.DependencyInjection;
using MyPlanner.Application;
using MyPlanner.Application.Abstractions;
using MyPlanner.Application.Records;
using MyPlanner.Domain.Fitness;
using MyPlanner.Domain.Habits;
using MyPlanner.Domain.Time;
using MyPlanner.SharedUI;
using MyPlanner.SharedUI.Pages;
using Xunit;

namespace MyPlanner.ComponentTests;

public sealed class FitnessHabitTests : BunitContext
{
    public FitnessHabitTests()
    {
        Services.AddLogging();
        Services.AddSingleton(TimeProvider.System);
        Services.AddSingleton<ISettingsStore, FakeSettingsStore>();
        Services.AddSingleton<ISecureStorage, FakeSecureStorage>();
        Services.AddSingleton<IPinHasher, FakePinHasher>();
        Services.AddSingleton<IDocumentStore, InMemoryDocumentStore>();
        Services.AddSingleton<MyPlanner.Application.Integration.IJsonApiClient, OfflineApiClient>();
        Services.AddSingleton<MyPlanner.Application.Integration.IApiResponseCache, EmptyApiCache>();
        Services.AddSingleton<MyPlanner.Application.Planning.IFocusStore, EmptyFocusStore>();
        Services.AddApplication();
        Services.AddSharedUI();
    }

    [Fact]
    public async Task Adding_sets_marks_the_linked_habit_once()
    {
        var records = Services.GetRequiredService<RecordService>();
        var today = DateOnly.FromDateTime(
            TimeZoneInfo.ConvertTime(TimeProvider.System.GetUtcNow(), AppTimeZone.Zone).DateTime);
        var habit = Habit.Create("Спорт", false, Enum.GetValues<DayOfWeek>(), today).Value;
        var workout = Workout.Create(today, "Ноги").Value;
        await records.SaveAsync(habit, CancellationToken.None);
        await records.SaveAsync(workout, CancellationToken.None);
        await records.SaveAsync(new FitnessSettings { HabitId = habit.Id }, CancellationToken.None);

        var page = Render<FitnessPage>();
        page.WaitForElement("[data-workout] .task__actions button").Click();

        for (var sets = 1; sets <= 2; sets++)
        {
            page.Find("[data-form=set] input[type=number]").Change("10");
            page.Find("[data-action=add-set]").Click();
            var expected = sets;
            page.WaitForAssertion(() => Assert.Equal(expected, page.FindAll("[data-workout] li").Count));
        }

        var saved = (await records.ListAsync<Habit>(CancellationToken.None)).Value;
        Assert.True(Assert.Single(saved).IsMarked(today));
    }
}

internal sealed class EmptyFocusStore : MyPlanner.Application.Planning.IFocusStore
{
    public Task<MyPlanner.Domain.Planning.FocusSession?> GetActiveAsync(CancellationToken cancellationToken) =>
        Task.FromResult<MyPlanner.Domain.Planning.FocusSession?>(null);

    public Task<IReadOnlyList<MyPlanner.Domain.Planning.FocusSession>> GetAllAsync(CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<MyPlanner.Domain.Planning.FocusSession>>([]);

    public Task SaveAsync(MyPlanner.Domain.Planning.FocusSession session, CancellationToken cancellationToken) =>
        Task.CompletedTask;
}
