using Bunit;
using Microsoft.Extensions.DependencyInjection;
using MyPlanner.Application;
using MyPlanner.Application.Abstractions;
using MyPlanner.Application.Device;
using MyPlanner.Application.Planning;
using MyPlanner.Application.Records;
using MyPlanner.SharedUI.Components;
using static MyPlanner.ComponentTests.PlanningPageTests;
using Xunit;

namespace MyPlanner.ComponentTests;

public sealed class QuickAddTests : BunitContext
{
    private readonly InMemoryTaskStore _tasks = new();

    public QuickAddTests()
    {
        Services.AddLogging();
        Services.AddSingleton(TimeProvider.System);
        Services.AddSingleton<ITaskStore>(_tasks);
        Services.AddSingleton<IFocusStore>(new InMemoryFocusStore());
        Services.AddSingleton<IDocumentStore, InMemoryDocumentStore>();
        Services.AddSingleton<MyPlanner.Application.Integration.IJsonApiClient, OfflineApiClient>();
        Services.AddSingleton<MyPlanner.Application.Integration.IApiResponseCache, EmptyApiCache>();
        Services.AddApplication();
    }

    [Fact]
    public void Dictated_text_fills_the_field_and_is_not_saved_by_itself()
    {
        Services.AddSingleton<ISpeechInput>(new FakeSpeech("Купить хлеб"));
        var form = Render<QuickAdd>();

        form.Find("button[data-action=dictate]").Click();

        Assert.Equal("Купить хлеб", form.Find("#quick-input").GetAttribute("value"));
        Assert.Empty(_tasks.Items);
    }

    [Fact]
    public void Dictation_is_hidden_when_the_device_cannot_do_it()
    {
        var form = Render<QuickAdd>();

        Assert.Empty(form.FindAll("button[data-action=dictate]"));
    }

    private sealed class FakeSpeech(string text) : ISpeechInput
    {
        public bool IsSupported => true;

        public Task<string?> ListenAsync(string prompt, CancellationToken cancellationToken) =>
            Task.FromResult<string?>(text);
    }
}
