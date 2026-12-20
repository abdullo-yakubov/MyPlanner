using Microsoft.Extensions.Logging;
using MyPlanner.Application;
using MyPlanner.Application.Abstractions;
using MyPlanner.Infrastructure;
using MyPlanner.Infrastructure.Persistence;
using MyPlanner.Application.Device;
using MyPlanner.Application.Notifications;
using MyPlanner.Mobile.AndroidPlatform;
using MyPlanner.Mobile.Services;
using MyPlanner.SharedUI;
using ISecureStorage = MyPlanner.Application.Abstractions.ISecureStorage;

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

        // Платформенные реализации V0.3.0 заменяют заглушки, зарегистрированные в AddApplication.
        builder.Services.AddSingleton<INotificationScheduler, AndroidNotificationScheduler>();
        builder.Services.AddSingleton<IDeviceFeatures, AndroidDeviceFeatures>();
        builder.Services.AddSingleton<IBiometricAuthenticator, AndroidBiometricAuthenticator>();
        builder.Services.AddSingleton<IWidgetPublisher, AndroidWidgetPublisher>();
        builder.Services.AddSingleton<IFileTransfer, AndroidFileTransfer>();
        builder.Services.AddSingleton<ISpeechInput, AndroidSpeechInput>();
        builder.Services.AddSingleton<IHapticFeedback, AndroidHapticFeedback>();

        var app = builder.Build();

        // Схема должна быть актуальной до первого обращения UI к базе. Task.Run исключает deadlock на UI-потоке.
        var migrator = app.Services.GetRequiredService<SchemaMigrator>();
        Task.Run(() => migrator.MigrateAsync(CancellationToken.None)).GetAwaiter().GetResult();

        return app;
    }
}
