using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using MyPlanner.Application;
using MyPlanner.Application.Abstractions;
using MyPlanner.Application.Device;
using MyPlanner.Domain.Profile;
using MyPlanner.Application.Planning;
using MyPlanner.Application.Records;
using MyPlanner.Domain.Habits;
using MyPlanner.Domain.Planning;
using Xunit;

namespace MyPlanner.ComponentTests;

public sealed class PlanningPageTests : BunitContext
{
    private readonly InMemoryTaskStore _tasks = new();
    private readonly InMemoryFocusStore _sessions = new();
    private readonly CountingHaptics _haptics = new();

    public PlanningPageTests()
    {
        Services.AddLogging();
        Services.AddSingleton(TimeProvider.System);
        Services.AddSingleton<ITaskStore>(_tasks);
        Services.AddSingleton<IFocusStore>(_sessions);
        Services.AddSingleton<IDocumentStore, InMemoryDocumentStore>();
        Services.AddSingleton<MyPlanner.Application.Integration.IJsonApiClient, OfflineApiClient>();
        Services.AddSingleton<MyPlanner.Application.Integration.IApiResponseCache, EmptyApiCache>();
        Services.AddSingleton<IHapticFeedback>(_haptics);
        Services.AddApplication();
        JSInterop.Mode = JSRuntimeMode.Loose;
    }

    [Fact]
    public void Quick_add_saves_only_after_the_preview_is_confirmed()
    {
        var page = Render<Tasks>();

        page.Find("button.fab").Click();
        page.Find("#quick-input").Input("Купить хлеб #дом");
        page.Find("form").Submit();

        Assert.Contains("Купить хлеб", page.Find("[data-preview]").TextContent, StringComparison.Ordinal);
        Assert.Empty(_tasks.Items);

        page.Find("button[data-action=save]").Click();

        page.WaitForAssertion(() => Assert.Single(page.FindAll("li.task")));
        Assert.Equal("Купить хлеб", Assert.Single(_tasks.Items.Values).Details.Title);
    }

    [Fact]
    public async Task Completing_a_task_removes_it_from_the_active_list_and_can_be_undone()
    {
        await Services.GetRequiredService<TaskService>()
            .CreateAsync(new TaskDraft { Title = "Отчёт" }, CancellationToken.None);
        var page = Render<Tasks>();

        page.Find("button[data-action=complete]").Click();
        page.WaitForAssertion(() => Assert.Empty(page.FindAll("li.task")));

        page.Find("button[data-action=undo]").Click();
        page.WaitForAssertion(() => Assert.Single(page.FindAll("li.task")));
    }

    [Fact]
    public void Timer_can_be_started_paused_and_stopped()
    {
        var page = Render<MyPlanner.SharedUI.Pages.Productivity.Timer>();

        page.Find("button[data-action=pomodoro]").Click();
        page.WaitForElement("button[data-action=pause]").Click();
        page.WaitForElement("button[data-action=resume]");
        page.Find("button[data-action=stop]").Click();

        page.WaitForElement("button[data-action=pomodoro]");
        Assert.False(Assert.Single(_sessions.Items.Values).IsActive);
    }

    [Fact]
    public async Task Today_works_offline_and_shows_local_tasks()
    {
        RegisterTodayServices();
        var planner = Services.GetRequiredService<TaskService>();
        await planner.CreateAsync(
            new TaskDraft { Title = "Прочитать главу", DueDate = planner.Today, DueTime = new TimeOnly(19, 0) },
            CancellationToken.None);

        var page = Render<Today>();

        Assert.Contains("Нет сети", page.Markup, StringComparison.Ordinal);
        Assert.Contains("Прочитать главу", page.Find("[data-card=timeline]").TextContent, StringComparison.Ordinal);
        Assert.Equal("0 из 1", page.Find("[data-progress]").TextContent);
    }

    [Fact]
    public void Today_card_can_be_hidden()
    {
        RegisterTodayServices();
        var page = Render<Today>();

        page.Find("button[data-action=configure]").Click();
        page.Find("input[data-card-toggle=timeline]").Change(false);

        page.WaitForAssertion(() => Assert.Empty(page.FindAll("[data-card=timeline]")));
    }

    [Fact]
    public void Quick_focus_starts_a_session_and_opens_the_timer()
    {
        RegisterTodayServices();
        var page = Render<Today>();

        page.Find("button[data-action=quick-focus]").Click();

        page.WaitForAssertion(() => Assert.EndsWith("/timer", Services.GetRequiredService<NavigationManager>().Uri, StringComparison.Ordinal));
        var session = Assert.Single(_sessions.Items.Values);
        Assert.True(session.IsActive);
        Assert.Null(session.TaskId);
        Assert.Equal(1, _haptics.Count);
    }

    [Fact]
    public async Task Habit_streak_card_marks_a_habit_for_today()
    {
        RegisterTodayServices();
        var records = Services.GetRequiredService<RecordService>();
        var today = Services.GetRequiredService<TaskService>().Today;
        var habit = Habit.Create("Зарядка", false, Enum.GetValues<DayOfWeek>(), today).Value;
        await records.SaveAsync(habit, CancellationToken.None);

        var page = Render<Today>();
        Assert.Contains("Зарядка", page.Find("[data-card=streaks]").TextContent, StringComparison.Ordinal);

        page.Find("button[data-action=mark-habit]").Click();

        page.WaitForElement(".streak--done .streak__check");
        var saved = (await records.ListAsync<Habit>(CancellationToken.None)).Value;
        Assert.True(Assert.Single(saved).IsMarked(today));
        Assert.Equal(1, _haptics.Count);
    }

    [Fact]
    public void Empty_tasks_screen_opens_quick_add()
    {
        var page = Render<Tasks>();

        page.WaitForElement("button[data-action=empty]").Click();

        page.WaitForElement("#quick-input");
    }

    [Fact]
    public void Empty_habits_screen_points_to_the_add_form()
    {
        var page = Render<HabitsPage>();

        var action = page.WaitForElement("label[data-action=empty]");

        Assert.Equal("habit-title", action.GetAttribute("for"));
        Assert.NotNull(page.Find("#habit-title"));
    }

    [Fact]
    public async Task Morning_plan_moves_an_overdue_task_to_today_and_marks_it_as_top()
    {
        var planner = Services.GetRequiredService<TaskService>();
        await planner.CreateAsync(
            new TaskDraft { Title = "Долг", DueDate = planner.Today.AddDays(-1) },
            CancellationToken.None);
        var page = Render<MorningPlan>();

        page.Find("button[data-action=to-today]").Click();
        page.WaitForElement("button[data-top]").Click();

        page.WaitForAssertion(() => Assert.Equal("true", page.Find("button[data-top]").GetAttribute("aria-pressed")));
        Assert.Equal(planner.Today, Assert.Single(_tasks.Items.Values).Details.DueDate);
    }

    [Fact]
    public async Task Day_wrap_up_moves_unfinished_tasks_to_tomorrow()
    {
        var planner = Services.GetRequiredService<TaskService>();
        await planner.CreateAsync(new TaskDraft { Title = "Не успел", DueDate = planner.Today }, CancellationToken.None);
        var page = Render<DayWrapUp>();

        page.Find("button[data-action=move-all]").Click();

        page.WaitForAssertion(() =>
            Assert.Equal(planner.Today.AddDays(1), Assert.Single(_tasks.Items.Values).Details.DueDate));
    }

    [Fact]
    public void Manual_time_appears_in_the_timer_history()
    {
        var page = Render<MyPlanner.SharedUI.Pages.Productivity.Timer>();

        page.Find("#manual-minutes").Change("45");
        page.Find("#manual-minutes").Closest("form")!.Submit();

        page.WaitForAssertion(() => Assert.Contains("45 мин", page.Find("[data-history]").TextContent, StringComparison.Ordinal));
    }

    [Fact]
    public async Task Calendar_shows_tasks_due_today_and_can_return_to_today()
    {
        var planner = Services.GetRequiredService<TaskService>();
        await planner.CreateAsync(
            new TaskDraft { Title = "Сдать отчёт", DueDate = planner.Today },
            CancellationToken.None);

        var page = Render<CalendarPage>();

        Assert.Contains("Сдать отчёт", page.Find("[data-task]").TextContent, StringComparison.Ordinal);
        Assert.Empty(page.FindAll("button[data-action=today]"));

        page.Find("button[aria-label=Вперёд]").Click();
        Assert.Empty(page.FindAll("[data-task]"));

        page.Find("button[data-action=today]").Click();
        Assert.Single(page.FindAll("[data-task]"));
    }

    [Fact]
    public void Secondary_pages_render_with_empty_storage()
    {
        RegisterTodayServices();

        Render<Today>();
        Render<BoardPage>();
        Render<MatrixPage>();
        Render<TemplatesPage>();
        Render<CalendarPage>();
        Render<GoalsPage>();
        Render<HabitsPage>();
        Render<NotesPage>();
        Render<SleepPage>();
        Render<MorningPlan>();
        Render<DayWrapUp>();
    }

    private void RegisterTodayServices()
    {
        Services.AddSingleton<IProfileStore, EmptyProfileStore>();
        Services.AddSingleton<IConnectivityService, OfflineConnectivity>();
    }

    private sealed class CountingHaptics : IHapticFeedback
    {
        public int Count { get; private set; }

        public void Confirm() => Count++;
    }

    private sealed class EmptyProfileStore : IProfileStore
    {
        public Task<UserProfile?> GetAsync(CancellationToken cancellationToken) => Task.FromResult<UserProfile?>(null);

        public Task SaveAsync(UserProfile profile, CancellationToken cancellationToken) => Task.CompletedTask;
    }

    private sealed class OfflineConnectivity : IConnectivityService
    {
        public bool IsOnline => false;
    }

    internal sealed class InMemoryTaskStore : ITaskStore
    {
        public Dictionary<Guid, PlanTask> Items { get; } = [];

        public Task<IReadOnlyList<PlanTask>> GetAllAsync(CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<PlanTask>>(Items.Values.ToArray());

        public Task<PlanTask?> GetAsync(Guid id, CancellationToken cancellationToken) =>
            Task.FromResult(Items.GetValueOrDefault(id));

        public Task ApplyAsync(IReadOnlyList<PlanTask> upserts, IReadOnlyList<Guid> deletes, CancellationToken cancellationToken)
        {
            foreach (var task in upserts)
            {
                Items[task.Id] = task;
            }

            foreach (var id in deletes)
            {
                Items.Remove(id);
            }

            return Task.CompletedTask;
        }
    }

    internal sealed class InMemoryFocusStore : IFocusStore
    {
        public Dictionary<Guid, FocusSession> Items { get; } = [];

        public Task<FocusSession?> GetActiveAsync(CancellationToken cancellationToken) =>
            Task.FromResult(Items.Values.SingleOrDefault(s => s.IsActive));

        public Task<IReadOnlyList<FocusSession>> GetAllAsync(CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<FocusSession>>(Items.Values.ToArray());

        public Task SaveAsync(FocusSession session, CancellationToken cancellationToken)
        {
            Items[session.Id] = session;
            return Task.CompletedTask;
        }
    }
}
