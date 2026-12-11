using Microsoft.Extensions.Logging;
using MyPlanner.Application.Abstractions;
using MyPlanner.Domain.Common;
using MyPlanner.Domain.Profile;
using MyPlanner.Domain.Settings;

namespace MyPlanner.Application.Services;

public sealed partial class SettingsService(ISettingsStore store, ILogger<SettingsService> logger)
{
    public async Task<Result<AppSettings>> GetAsync(CancellationToken cancellationToken)
    {
        try
        {
            var stored = await store.GetAsync(cancellationToken).ConfigureAwait(false);
            return Result.Ok(stored ?? AppSettings.Default);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            LogStorageFailure(logger, nameof(GetAsync), ex);
            return Result.Fail<AppSettings>(StorageError);
        }
    }

    public async Task<Result<AppSettings>> UpdateAsync(
        ThemeMode theme,
        int autoLockMinutes,
        bool reducedMotion,
        CancellationToken cancellationToken)
    {
        var created = AppSettings.Create(theme, autoLockMinutes, reducedMotion);
        if (created.IsFailure)
        {
            return created;
        }

        try
        {
            await store.SaveAsync(created.Value, cancellationToken).ConfigureAwait(false);
            return created;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            LogStorageFailure(logger, nameof(UpdateAsync), ex);
            return Result.Fail<AppSettings>(StorageError);
        }
    }

    internal static readonly DomainError StorageError = new("storage.failed", "Не удалось сохранить данные. Повторите попытку.");

    [LoggerMessage(Level = LogLevel.Error, EventId = 1001, Message = "Сбой операции настроек: {Operation}")]
    private static partial void LogStorageFailure(ILogger logger, string operation, Exception exception);
}

public sealed partial class ProfileService(IProfileStore store, ILogger<ProfileService> logger)
{
    public async Task<Result<UserProfile?>> GetAsync(CancellationToken cancellationToken)
    {
        try
        {
            var profile = await store.GetAsync(cancellationToken).ConfigureAwait(false);
            return Result.Ok(profile);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            LogStorageFailure(logger, nameof(GetAsync), ex);
            return Result.Fail<UserProfile?>(SettingsService.StorageError);
        }
    }

    public async Task<Result<UserProfile>> SaveAsync(string? displayName, CancellationToken cancellationToken)
    {
        var created = UserProfile.Create(displayName);
        if (created.IsFailure)
        {
            return created;
        }

        try
        {
            await store.SaveAsync(created.Value, cancellationToken).ConfigureAwait(false);
            return created;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            LogStorageFailure(logger, nameof(SaveAsync), ex);
            return Result.Fail<UserProfile>(SettingsService.StorageError);
        }
    }

    [LoggerMessage(Level = LogLevel.Error, EventId = 1002, Message = "Сбой операции профиля: {Operation}")]
    private static partial void LogStorageFailure(ILogger logger, string operation, Exception exception);
}
