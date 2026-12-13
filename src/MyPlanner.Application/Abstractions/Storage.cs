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

/// <summary>Описание резервной копии: что в ней лежит. Counts — число записей по разделам.</summary>
public sealed record BackupSummary(
    int FormatVersion,
    int SchemaVersion,
    DateTimeOffset CreatedAtUtc,
    IReadOnlyDictionary<string, int> Counts);

/// <summary>Локальная зашифрованная резервная копия всех данных приложения. Облако не используется.</summary>
public interface IBackupService
{
    Task<Domain.Common.Result<byte[]>> CreateAsync(string password, CancellationToken cancellationToken = default);

    /// <summary>Проверяет пароль, целостность и версию без изменения данных.</summary>
    Task<Domain.Common.Result<BackupSummary>> InspectAsync(byte[] backup, string password, CancellationToken cancellationToken = default);

    /// <summary>Полностью заменяет данные содержимым копии одной транзакцией.</summary>
    Task<Domain.Common.Result<BackupSummary>> RestoreAsync(byte[] backup, string password, CancellationToken cancellationToken = default);
}

/// <summary>Сохранение и выбор файлов средствами платформы.</summary>
public interface IFileTransfer
{
    Task<Domain.Common.Result> SaveAsync(string fileName, string mimeType, byte[] content, CancellationToken cancellationToken = default);

    /// <summary>Значение null — пользователь отменил выбор.</summary>
    Task<Domain.Common.Result<byte[]?>> PickAsync(CancellationToken cancellationToken = default);
}
