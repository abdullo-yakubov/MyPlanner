using System.Globalization;
using Microsoft.Extensions.Logging;
using MyPlanner.Application.Abstractions;
using MyPlanner.Domain.Common;
using MyPlanner.Domain.Security;
using MyPlanner.Domain.Settings;

namespace MyPlanner.Application.Services;

/// <summary>PIN-код: хранение хеша и защита от перебора. Состояние блокировки переживает перезапуск приложения.</summary>
public sealed partial class PinService(
    ISecureStorage secureStorage,
    IPinHasher hasher,
    TimeProvider timeProvider,
    ILogger<PinService> logger)
{
    public const int MaxFailedAttempts = 5;
    public static readonly TimeSpan LockoutDuration = TimeSpan.FromSeconds(30);

    internal const string HashKey = "security.pin.hash";
    internal const string FailuresKey = "security.pin.failures";
    internal const string LockedUntilKey = "security.pin.locked_until";

    public async Task<bool> HasPinAsync(CancellationToken cancellationToken)
    {
        var hash = await secureStorage.GetAsync(HashKey, cancellationToken).ConfigureAwait(false);
        return !string.IsNullOrEmpty(hash);
    }

    public async Task<Result> SetPinAsync(string pin, CancellationToken cancellationToken)
    {
        var validation = PinPolicy.Validate(pin);
        if (validation.IsFailure)
        {
            return validation;
        }

        try
        {
            await secureStorage.SetAsync(HashKey, hasher.Hash(pin), cancellationToken).ConfigureAwait(false);
            await secureStorage.RemoveAsync(FailuresKey, cancellationToken).ConfigureAwait(false);
            await secureStorage.RemoveAsync(LockedUntilKey, cancellationToken).ConfigureAwait(false);
            return Result.Ok();
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            LogFailure(logger, nameof(SetPinAsync), ex);
            return Result.Fail(SettingsService.StorageError);
        }
    }

    /// <summary>Проверяет PIN. Возвращает Ok(true) при совпадении, Ok(false) при неверном PIN, Fail при блокировке или сбое хранилища.</summary>
    public async Task<Result<bool>> VerifyAsync(string pin, CancellationToken cancellationToken)
    {
        try
        {
            var storedHash = await secureStorage.GetAsync(HashKey, cancellationToken).ConfigureAwait(false);
            if (string.IsNullOrEmpty(storedHash))
            {
                return Result.Fail<bool>(new DomainError("pin.not_set", "PIN-код не задан."));
            }

            var now = timeProvider.GetUtcNow();
            var lockedUntil = await ReadDateAsync(LockedUntilKey, cancellationToken).ConfigureAwait(false);
            if (lockedUntil is { } until && now < until)
            {
                var seconds = Math.Ceiling((until - now).TotalSeconds);
                return Result.Fail<bool>(new DomainError(
                    "pin.locked",
                    $"Слишком много попыток. Повторите через {seconds.ToString(CultureInfo.InvariantCulture)} с."));
            }

            if (hasher.Verify(pin, storedHash))
            {
                await secureStorage.RemoveAsync(FailuresKey, cancellationToken).ConfigureAwait(false);
                await secureStorage.RemoveAsync(LockedUntilKey, cancellationToken).ConfigureAwait(false);
                return Result.Ok(true);
            }

            var failures = await ReadIntAsync(FailuresKey, cancellationToken).ConfigureAwait(false) + 1;
            if (failures >= MaxFailedAttempts)
            {
                await secureStorage.SetAsync(
                    LockedUntilKey,
                    now.Add(LockoutDuration).ToString("O", CultureInfo.InvariantCulture),
                    cancellationToken).ConfigureAwait(false);
                await secureStorage.RemoveAsync(FailuresKey, cancellationToken).ConfigureAwait(false);
            }
            else
            {
                await secureStorage.SetAsync(
                    FailuresKey,
                    failures.ToString(CultureInfo.InvariantCulture),
                    cancellationToken).ConfigureAwait(false);
            }

            return Result.Ok(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            LogFailure(logger, nameof(VerifyAsync), ex);
            return Result.Fail<bool>(SettingsService.StorageError);
        }
    }

    private async Task<int> ReadIntAsync(string key, CancellationToken cancellationToken)
    {
        var raw = await secureStorage.GetAsync(key, cancellationToken).ConfigureAwait(false);
        return int.TryParse(raw, NumberStyles.None, CultureInfo.InvariantCulture, out var value) ? value : 0;
    }

    private async Task<DateTimeOffset?> ReadDateAsync(string key, CancellationToken cancellationToken)
    {
        var raw = await secureStorage.GetAsync(key, cancellationToken).ConfigureAwait(false);
        return DateTimeOffset.TryParse(raw, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var value)
            ? value
            : null;
    }

    [LoggerMessage(Level = LogLevel.Error, EventId = 1003, Message = "Сбой операции PIN: {Operation}")]
    private static partial void LogFailure(ILogger logger, string operation, Exception exception);
}

/// <summary>Управляет блокировкой интерфейса при уходе приложения в фон и возврате в него.</summary>
public sealed class AppLockService(
    SettingsService settingsService,
    PinService pinService,
    TimeProvider timeProvider)
{
    private DateTimeOffset? _backgroundedAt;

    public bool IsLocked { get; private set; }

    public event Action? Changed;

    /// <summary>Вызывается при старте приложения: блокируем, если PIN задан.</summary>
    public async Task InitializeAsync(CancellationToken cancellationToken)
    {
        IsLocked = await pinService.HasPinAsync(cancellationToken).ConfigureAwait(false);
        Changed?.Invoke();
    }

    public void OnEnteredBackground()
    {
        _backgroundedAt = timeProvider.GetUtcNow();
    }

    public async Task OnResumedAsync(CancellationToken cancellationToken)
    {
        if (_backgroundedAt is not { } backgroundedAt)
        {
            return;
        }

        _backgroundedAt = null;

        if (!await pinService.HasPinAsync(cancellationToken).ConfigureAwait(false))
        {
            return;
        }

        var settings = await settingsService.GetAsync(cancellationToken).ConfigureAwait(false);
        var timeout = settings.IsSuccess ? settings.Value.AutoLockMinutes : AppSettings.DefaultAutoLockMinutes;

        if (AutoLockPolicy.IsLockRequired(backgroundedAt, timeProvider.GetUtcNow(), timeout))
        {
            IsLocked = true;
            Changed?.Invoke();
        }
    }

    /// <summary>Разблокировка отпечатком или лицом. Вызывающий проверяет, что пользователь включил эту функцию.</summary>
    public async Task<bool> UnlockWithBiometricsAsync(
        Device.IBiometricAuthenticator authenticator,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(authenticator);
        if (!await authenticator.AuthenticateAsync("Вход в MyPlanner", cancellationToken).ConfigureAwait(false))
        {
            return false;
        }

        IsLocked = false;
        Changed?.Invoke();
        return true;
    }

    public async Task<Result> UnlockAsync(string pin, CancellationToken cancellationToken)
    {
        var verified = await pinService.VerifyAsync(pin, cancellationToken).ConfigureAwait(false);
        if (verified.IsFailure)
        {
            return Result.Fail(verified.Error);
        }

        if (!verified.Value)
        {
            return Result.Fail(new DomainError("pin.invalid", "Неверный PIN-код."));
        }

        IsLocked = false;
        Changed?.Invoke();
        return Result.Ok();
    }
}
