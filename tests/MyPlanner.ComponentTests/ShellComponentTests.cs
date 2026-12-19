using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using MyPlanner.Application;
using MyPlanner.Application.Abstractions;
using MyPlanner.Application.Services;
using MyPlanner.Domain.Settings;
using MyPlanner.SharedUI;
using MyPlanner.SharedUI.State;
using Xunit;

namespace MyPlanner.ComponentTests;

public sealed class ShellComponentTests : BunitContext
{
    private readonly FakeSettingsStore _settingsStore = new();

    public ShellComponentTests()
    {
        Services.AddLogging();
        Services.AddSingleton(TimeProvider.System);
        Services.AddSingleton<ISettingsStore>(_settingsStore);
        Services.AddSingleton<ISecureStorage, FakeSecureStorage>();
        Services.AddSingleton<IPinHasher, FakePinHasher>();
        Services.AddSingleton<MyPlanner.Application.Records.IDocumentStore, InMemoryDocumentStore>();
        Services.AddSingleton<MyPlanner.Application.Integration.IJsonApiClient, OfflineApiClient>();
        Services.AddSingleton<MyPlanner.Application.Integration.IApiResponseCache, EmptyApiCache>();
        Services.AddApplication();
        Services.AddSharedUI();
    }

    [Fact]
    public void BottomNav_shows_the_five_tabs_in_order()
    {
        var nav = Render<BottomNav>();

        var titles = nav.FindAll("a span").Select(span => span.TextContent.Trim());

        Assert.Equal(["Сегодня", "Задачи", "Календарь", "Намаз", "Ещё"], titles);
    }

    [Theory]
    [InlineData("", "Сегодня")]
    [InlineData("prayer", "Намаз")]
    [InlineData("settings", "Ещё")]
    [InlineData("weather", "Ещё")]
    [InlineData("board", "Задачи")]
    [InlineData("calendar", "Календарь")]
    [InlineData("timer", "Ещё")]
    public void BottomNav_marks_the_tab_for_the_current_route(string route, string expectedTab)
    {
        var nav = Render<BottomNav>();

        Services.GetRequiredService<NavigationManager>().NavigateTo(route);

        nav.WaitForAssertion(() =>
            Assert.Equal(expectedTab, nav.Find("a[aria-current=page] span").TextContent.Trim()));
    }

    [Fact]
    public void StateView_error_is_announced_and_can_be_retried()
    {
        var retries = 0;
        var view = Render<StateView>(parameters => parameters
            .Add(p => p.Kind, StateKind.Error)
            .Add(p => p.Title, "Ошибка")
            .Add(p => p.OnRetry, () => retries++));

        view.Find("button").Click();

        Assert.Equal("alert", view.Find("div").GetAttribute("role"));
        Assert.Equal(1, retries);
    }

    [Fact]
    public void Settings_page_saves_the_selected_theme_and_applies_it()
    {
        var page = Render<Settings>();

        page.Find("button[data-theme-option=Dark]").Click();

        page.WaitForAssertion(() => Assert.Equal(ThemeMode.Dark, _settingsStore.Saved?.Theme));
        Assert.Equal(ThemeMode.Dark, Services.GetRequiredService<AppearanceState>().Current.Theme);
    }

    [Fact]
    public async Task LockScreen_unlocks_only_with_the_correct_pin()
    {
        await Services.GetRequiredService<PinService>().SetPinAsync("2580", CancellationToken.None);
        var appLock = Services.GetRequiredService<AppLockService>();
        await appLock.InitializeAsync(CancellationToken.None);
        var screen = Render<LockScreen>();

        screen.Find("input").Input("1111");
        screen.Find("form").Submit();

        screen.WaitForAssertion(() => Assert.Contains("Неверный PIN-код", screen.Markup, StringComparison.Ordinal));
        Assert.True(appLock.IsLocked);

        screen.Find("input").Input("2580");
        screen.Find("form").Submit();

        screen.WaitForAssertion(() => Assert.False(appLock.IsLocked));
    }
}
