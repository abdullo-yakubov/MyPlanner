using MyPlanner.Domain.Profile;
using MyPlanner.Domain.Settings;

namespace MyPlanner.Application.Abstractions;

/// <summary>Хранилище настроек (реализация — SQLite через EF Core).</summary>
public interface ISettingsStore
{
    Task<AppSettings?> GetAsync(CancellationToken cancellationToken);

    Task SaveAsync(AppSettings settings, CancellationToken cancellationToken);
}

/// <summary>Хранилище локального профиля.</summary>
public interface IProfileStore
{
    Task<UserProfile?> GetAsync(CancellationToken cancellationToken);

    Task SaveAsync(UserProfile profile, CancellationToken cancellationToken);
}

/// <summary>Защищённое key-value хранилище для секретов (реализация — SecureStorage платформы).</summary>
public interface ISecureStorage
{
    Task<string?> GetAsync(string key, CancellationToken cancellationToken);

    Task SetAsync(string key, string value, CancellationToken cancellationToken);

    Task RemoveAsync(string key, CancellationToken cancellationToken);
}

/// <summary>Хеширование PIN-кода. Соль и параметры формата зашиты в результат хеширования.</summary>
public interface IPinHasher
{
    string Hash(string pin);

    bool Verify(string pin, string storedHash);
}

/// <summary>Состояние сети. Приложение работает офлайн, сеть нужна только для будущих API-функций.</summary>
public interface IConnectivityService
{
    bool IsOnline { get; }
}

/// <summary>Резервное копирование (интерфейс; реализация запланирована на V0.2.0+).</summary>
public interface IBackupService
{
    Task<Domain.Common.Result<string>> CreateBackupAsync(CancellationToken cancellationToken);
}

/// <summary>Локальные уведомления (интерфейс; реализация запланирована на V0.2.0+).</summary>
public interface INotificationService
{
    Task<Domain.Common.Result> ShowAsync(string title, string body, CancellationToken cancellationToken);
}
