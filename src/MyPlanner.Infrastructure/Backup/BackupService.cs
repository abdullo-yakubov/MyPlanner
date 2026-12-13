using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using MyPlanner.Application.Abstractions;
using MyPlanner.Domain.Common;
using MyPlanner.Infrastructure.Persistence;

namespace MyPlanner.Infrastructure.Backup;

/// <summary>
/// Резервная копия всех таблиц. PIN в копию не входит: он лежит в защищённом хранилище устройства, а не в базе.
/// </summary>
public sealed partial class BackupService(
    IDbContextFactory<AppDbContext> contextFactory,
    TimeProvider timeProvider,
    ILogger<BackupService> logger) : IBackupService
{
    public const int MinPasswordLength = 8;
    private const int MaxBackupBytes = 100 * 1024 * 1024;

    private static readonly DomainError PasswordTooShort =
        new("backup.password", "Пароль копии — не меньше 8 символов.");

    private static readonly DomainError Unreadable =
        new("backup.unreadable", "Не удалось открыть копию: неверный пароль или файл повреждён.");

    private static readonly DomainError NotABackup =
        new("backup.format", "Это не резервная копия MyPlanner или она создана более новой версией.");

    private static readonly DomainError StorageError =
        new("backup.storage", "Не удалось выполнить операцию. Данные на устройстве не изменены.");

    public async Task<Result<byte[]>> CreateAsync(string password, CancellationToken cancellationToken = default)
    {
        if (password is null || password.Length < MinPasswordLength)
        {
            return Result.Fail<byte[]>(PasswordTooShort);
        }

        try
        {
            await using var context = await contextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);

            // Одна транзакция чтения, чтобы таблицы соответствовали одному моменту времени.
            await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
            var content = new BackupContent(
                SchemaMigrator.CurrentSchemaVersion,
                timeProvider.GetUtcNow(),
                await context.AppSettings.AsNoTracking().ToListAsync(cancellationToken).ConfigureAwait(false),
                await context.UserProfiles.AsNoTracking().ToListAsync(cancellationToken).ConfigureAwait(false),
                await context.ApiCache.AsNoTracking().ToListAsync(cancellationToken).ConfigureAwait(false),
                await context.PlanTasks.AsNoTracking().ToListAsync(cancellationToken).ConfigureAwait(false),
                await context.FocusSessions.AsNoTracking().ToListAsync(cancellationToken).ConfigureAwait(false),
                await context.Documents.AsNoTracking().ToListAsync(cancellationToken).ConfigureAwait(false));

            var json = JsonSerializer.SerializeToUtf8Bytes(content);
            try
            {
                // Выведение ключа занимает заметное время и не должно блокировать интерфейс.
                return Result.Ok(await Task.Run(() => BackupCipher.Encrypt(json, password), cancellationToken).ConfigureAwait(false));
            }
            finally
            {
                CryptographicOperations.ZeroMemory(json);
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            LogFailure(logger, ex);
            return Result.Fail<byte[]>(StorageError);
        }
    }

    public async Task<Result<BackupSummary>> InspectAsync(byte[] backup, string password, CancellationToken cancellationToken = default)
    {
        var content = await OpenAsync(backup, password, cancellationToken).ConfigureAwait(false);
        return content.IsSuccess
            ? Result.Ok(Summarize(content.Value))
            : Result.Fail<BackupSummary>(content.Error);
    }

    public async Task<Result<BackupSummary>> RestoreAsync(byte[] backup, string password, CancellationToken cancellationToken = default)
    {
        var opened = await OpenAsync(backup, password, cancellationToken).ConfigureAwait(false);
        if (opened.IsFailure)
        {
            return Result.Fail<BackupSummary>(opened.Error);
        }

        var content = opened.Value;
        try
        {
            await using var context = await contextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);

            // Удаление и вставка в одной транзакции: при любой ошибке прежние данные остаются на месте.
            await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
            await context.AppSettings.ExecuteDeleteAsync(cancellationToken).ConfigureAwait(false);
            await context.UserProfiles.ExecuteDeleteAsync(cancellationToken).ConfigureAwait(false);
            await context.ApiCache.ExecuteDeleteAsync(cancellationToken).ConfigureAwait(false);
            await context.PlanTasks.ExecuteDeleteAsync(cancellationToken).ConfigureAwait(false);
            await context.FocusSessions.ExecuteDeleteAsync(cancellationToken).ConfigureAwait(false);
            await context.Documents.ExecuteDeleteAsync(cancellationToken).ConfigureAwait(false);

            context.AppSettings.AddRange(content.Settings);
            context.UserProfiles.AddRange(content.Profiles);
            context.ApiCache.AddRange(content.ApiCache);
            context.PlanTasks.AddRange(content.Tasks);
            context.FocusSessions.AddRange(content.FocusSessions);
            context.Documents.AddRange(content.Documents);

            await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
            return Result.Ok(Summarize(content));
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            LogFailure(logger, ex);
            return Result.Fail<BackupSummary>(StorageError);
        }
    }

    private static async Task<Result<BackupContent>> OpenAsync(byte[] backup, string password, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(backup);

        if (string.IsNullOrEmpty(password))
        {
            return Result.Fail<BackupContent>(PasswordTooShort);
        }

        if (backup.Length > MaxBackupBytes)
        {
            return Result.Fail<BackupContent>(NotABackup);
        }

        try
        {
            var json = await Task.Run(() => BackupCipher.Decrypt(backup, password), cancellationToken).ConfigureAwait(false);
            if (json is null)
            {
                return Result.Fail<BackupContent>(NotABackup);
            }

            var content = JsonSerializer.Deserialize<BackupContent>(json);
            CryptographicOperations.ZeroMemory(json);

            return content is { Settings: not null, Profiles: not null, ApiCache: not null, Tasks: not null, FocusSessions: not null, Documents: not null }
                && content.SchemaVersion is > 0 and <= SchemaMigrator.CurrentSchemaVersion
                    ? Result.Ok(content)
                    : Result.Fail<BackupContent>(NotABackup);
        }
        catch (Exception ex) when (ex is CryptographicException or JsonException)
        {
            return Result.Fail<BackupContent>(Unreadable);
        }
    }

    private static BackupSummary Summarize(BackupContent content)
    {
        var counts = content.Documents
            .GroupBy(d => d.Kind)
            .ToDictionary(g => g.Key, g => g.Count());
        counts["task"] = content.Tasks.Count;
        counts["focus-session"] = content.FocusSessions.Count;

        return new BackupSummary(BackupCipher.FormatVersion, content.SchemaVersion, content.CreatedAtUtc, counts);
    }

    [LoggerMessage(Level = LogLevel.Error, EventId = 3004, Message = "Сбой резервного копирования")]
    private static partial void LogFailure(ILogger logger, Exception exception);

    private sealed record BackupContent(
        int SchemaVersion,
        DateTimeOffset CreatedAtUtc,
        List<AppSettingsRow> Settings,
        List<UserProfileRow> Profiles,
        List<ApiCacheRow> ApiCache,
        List<PlanTaskRow> Tasks,
        List<FocusSessionRow> FocusSessions,
        List<DocumentRow> Documents);
}
