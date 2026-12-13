using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using MyPlanner.Application.Abstractions;
using MyPlanner.Application.Integration;
using MyPlanner.Application.Planning;
using MyPlanner.Infrastructure.Integration;
using MyPlanner.Infrastructure.Persistence;
using MyPlanner.Infrastructure.Security;

namespace MyPlanner.Infrastructure;

public static class DependencyInjection
{
    /// <summary>Регистрирует локальную SQLite-базу, хранилища и хеширование PIN. Путь к файлу передаёт хост приложения.</summary>
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, string databasePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(databasePath);

        services.TryAddSingleton(TimeProvider.System);

        services.AddDbContextFactory<AppDbContext>(options =>
            options.UseSqlite(new SqliteConnectionStringBuilder { DataSource = databasePath }.ToString()));

        services.AddSingleton<SchemaMigrator>();
        services.AddSingleton<ISettingsStore, SqliteSettingsStore>();
        services.AddSingleton<IProfileStore, SqliteProfileStore>();
        services.AddSingleton<IPinHasher, Pbkdf2PinHasher>();
        services.AddSingleton<ITaskStore, SqliteTaskStore>();
        services.AddSingleton<IFocusStore, SqliteFocusStore>();
        services.AddSingleton<MyPlanner.Application.Records.IDocumentStore, SqliteDocumentStore>();
        services.AddSingleton<IBackupService, Backup.BackupService>();

        services.AddHttpClient(ResilientJsonClient.HttpClientName);
        services.AddSingleton<IJsonApiClient, ResilientJsonClient>();
        services.AddSingleton<IApiResponseCache, SqliteApiResponseCache>();

        return services;
    }
}
