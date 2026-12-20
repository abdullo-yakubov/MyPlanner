using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using MyPlanner.Application.Integration;
using MyPlanner.Application.Planning;
using MyPlanner.Application.Prayer;
using MyPlanner.Application.Services;
using MyPlanner.Application.Weather;

namespace MyPlanner.Application;

public static class DependencyInjection
{
    /// <summary>
    /// Регистрирует сервисы приложения. Все сервисы без состояния запроса, поэтому регистрируются как singleton
    /// (хранилища сами создают контекст данных на каждую операцию — captive dependency исключена).
    /// </summary>
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        services.AddSingleton<SettingsService>();
        services.AddSingleton<ProfileService>();
        services.AddSingleton<PinService>();
        services.AddSingleton<AppLockService>();

        // Интеграция с интернетом: одна общая таблица дедупликации запросов на весь процесс.
        services.AddSingleton<InFlightRequests>();
        services.AddSingleton<CachedApiFetcher>();
        services.AddSingleton<WeatherService>();
        services.AddSingleton<PrayerService>();
        services.AddSingleton<ConnectedService>();

        // Напоминания и функции устройства. Платформа заменяет заглушки своими реализациями.
        services.AddSingleton<Device.AppInbox>();
        services.TryAddSingleton<Device.IDeviceFeatures, Device.UnsupportedDevice>();
        services.TryAddSingleton<Device.IBiometricAuthenticator, Device.UnsupportedDevice>();
        services.TryAddSingleton<Device.IWidgetPublisher, Device.UnsupportedDevice>();
        services.TryAddSingleton<Device.ISpeechInput, Device.UnsupportedDevice>();
        services.TryAddSingleton<Device.IHapticFeedback, Device.UnsupportedDevice>();
        services.TryAddSingleton<Notifications.INotificationScheduler, Notifications.UnsupportedNotificationScheduler>();
        services.AddSingleton<Notifications.ReminderService>();

        services.AddSingleton<TaskService>();
        services.AddSingleton<FocusService>();
        services.AddSingleton<Records.RecordService>();
        services.AddSingleton<Finance.FinanceService>();
        return services;
    }
}
