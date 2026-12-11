using Microsoft.Extensions.Logging;
using MyPlanner.Application;
using MyPlanner.Application.Abstractions;
using MyPlanner.Infrastructure;
using MyPlanner.Infrastructure.Persistence;
using MyPlanner.Mobile.Services;
using MyPlanner.SharedUI;

namespace MyPlanner.Mobile;

public static class MauiProgram
{
    public static MauiApp CreateMauiApp()
    {
        var builder = MauiApp.CreateBuilder();
        builder.UseMauiApp<App>();

        builder.Services.AddMauiBlazorWebView();
        builder.Services.AddApplication();
        builder.Services.AddInfrastructure(Path.Combine(FileSystem.AppDataDirectory, "myplanner.db"));
        builder.Services.AddSharedUI();
        builder.Services.AddSingleton<ISecureStorage, PlatformSecureStorage>();
        builder.Services.AddSingleton<IConnectivityService, PlatformConnectivityService>();

        var app = builder.Build();

        // Схема должна быть актуальной до первого обращения UI к базе. Task.Run исключает deadlock на UI-потоке.
        var migrator = app.Services.GetRequiredService<SchemaMigrator>();
        Task.Run(() => migrator.MigrateAsync(CancellationToken.None)).GetAwaiter().GetResult();

        return app;
    }
}
