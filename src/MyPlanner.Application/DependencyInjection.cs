using Microsoft.Extensions.DependencyInjection;
using MyPlanner.Application.Integration;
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
        return services;
    }
}
