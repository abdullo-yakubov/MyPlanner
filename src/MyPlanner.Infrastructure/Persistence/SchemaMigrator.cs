using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace MyPlanner.Infrastructure.Persistence;

/// <summary>
/// Версионирование схемы SQLite через PRAGMA user_version.
/// Каждая миграция выполняется атомарно в транзакции. Миграции только добавляются, уже выпущенные не изменяются.
/// </summary>
public sealed partial class SchemaMigrator(IDbContextFactory<AppDbContext> contextFactory, ILogger<SchemaMigrator> logger)
{
    public const int CurrentSchemaVersion = 4;

    private static readonly SchemaStep[] Steps =
    [
        new(1, "Начальная схема: настройки и профиль", """
            CREATE TABLE app_settings (
                id INTEGER NOT NULL PRIMARY KEY CHECK (id = 1),
                theme INTEGER NOT NULL CHECK (theme BETWEEN 0 AND 2),
                auto_lock_minutes INTEGER NOT NULL CHECK (auto_lock_minutes BETWEEN 1 AND 60),
                reduced_motion INTEGER NOT NULL CHECK (reduced_motion IN (0, 1)),
                updated_at_utc TEXT NOT NULL
            );
            CREATE TABLE user_profile (
                id INTEGER NOT NULL PRIMARY KEY CHECK (id = 1),
                display_name TEXT NOT NULL CHECK (length(display_name) BETWEEN 1 AND 50),
                created_at_utc TEXT NOT NULL,
                updated_at_utc TEXT NOT NULL
            );
            """),
        new(2, "Кэш ответов внешних API (погода, намаз)", """
            CREATE TABLE api_cache (
                cache_key TEXT NOT NULL PRIMARY KEY CHECK (length(cache_key) BETWEEN 1 AND 300),
                body TEXT NOT NULL CHECK (length(body) BETWEEN 1 AND 2097152),
                fetched_at_utc TEXT NOT NULL
            );
            """),
        new(3, "Задачи и сессии фокуса", """
            CREATE TABLE planning_tasks (
                id TEXT NOT NULL PRIMARY KEY,
                document TEXT NOT NULL CHECK (length(document) > 0),
                updated_at_utc TEXT NOT NULL
            );
            CREATE TABLE focus_sessions (
                id TEXT NOT NULL PRIMARY KEY,
                task_id TEXT NULL,
                planned_minutes INTEGER NULL CHECK (planned_minutes BETWEEN 1 AND 480),
                started_at_utc TEXT NOT NULL,
                paused_at_utc TEXT NULL,
                paused_seconds INTEGER NOT NULL CHECK (paused_seconds >= 0),
                ended_at_utc TEXT NULL
            );
            CREATE UNIQUE INDEX ux_focus_sessions_active
                ON focus_sessions ((ended_at_utc IS NULL)) WHERE ended_at_utc IS NULL;
            """),
        new(4, "Календарь, цели, привычки, заметки, сон и категории времени", """
            CREATE TABLE documents (
                kind TEXT NOT NULL CHECK (length(kind) BETWEEN 1 AND 40),
                id TEXT NOT NULL,
                document TEXT NOT NULL CHECK (length(document) > 0),
                updated_at_utc TEXT NOT NULL,
                PRIMARY KEY (kind, id)
            );
            ALTER TABLE focus_sessions ADD COLUMN category TEXT NULL;
            """),
    ];

    public async Task MigrateAsync(CancellationToken cancellationToken)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        var connection = context.Database.GetDbConnection();
        await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var current = await ReadVersionAsync(context, cancellationToken).ConfigureAwait(false);

            if (current > CurrentSchemaVersion)
            {
                throw new InvalidOperationException(
                    $"Версия схемы базы ({current}) новее, чем поддерживает приложение ({CurrentSchemaVersion}).");
            }

            foreach (var step in Steps.Where(s => s.Version > current).OrderBy(s => s.Version))
            {
                await ApplyAsync(context, step, cancellationToken).ConfigureAwait(false);
                LogMigrationApplied(logger, step.Version, step.Description);
            }
        }
        finally
        {
            await connection.CloseAsync().ConfigureAwait(false);
        }
    }

    private static async Task<int> ReadVersionAsync(AppDbContext context, CancellationToken cancellationToken)
    {
        var connection = context.Database.GetDbConnection();
        await using var command = connection.CreateCommand();
        command.CommandText = "PRAGMA user_version;";
        var result = await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false);
        return Convert.ToInt32(result, System.Globalization.CultureInfo.InvariantCulture);
    }

    private static async Task ApplyAsync(AppDbContext context, SchemaStep step, CancellationToken cancellationToken)
    {
        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        await context.Database.ExecuteSqlRawAsync(step.Sql, cancellationToken).ConfigureAwait(false);

        // Версия — целое число из константного набора шагов, параметризация PRAGMA в SQLite невозможна.
        var setVersion = FormattableString.Invariant($"PRAGMA user_version = {step.Version};");
        await context.Database.ExecuteSqlRawAsync(setVersion, cancellationToken).ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
    }

    [LoggerMessage(Level = LogLevel.Information, EventId = 2001, Message = "Применена миграция схемы {Version}: {Description}")]
    private static partial void LogMigrationApplied(ILogger logger, int version, string description);

    private sealed record SchemaStep(int Version, string Description, string Sql);
}
