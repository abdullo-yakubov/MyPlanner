using MyPlanner.Application.Abstractions;
using MyPlanner.Domain.Settings;

namespace MyPlanner.ComponentTests;

internal sealed class FakeSettingsStore : ISettingsStore
{
    public AppSettings? Saved { get; private set; }

    public Task<AppSettings?> GetAsync(CancellationToken cancellationToken) => Task.FromResult(Saved);

    public Task SaveAsync(AppSettings settings, CancellationToken cancellationToken)
    {
        Saved = settings;
        return Task.CompletedTask;
    }
}

internal sealed class FakeSecureStorage : ISecureStorage
{
    private readonly Dictionary<string, string> _values = [];

    public Task<string?> GetAsync(string key, CancellationToken cancellationToken) =>
        Task.FromResult(_values.GetValueOrDefault(key));

    public Task SetAsync(string key, string value, CancellationToken cancellationToken)
    {
        _values[key] = value;
        return Task.CompletedTask;
    }

    public Task RemoveAsync(string key, CancellationToken cancellationToken)
    {
        _values.Remove(key);
        return Task.CompletedTask;
    }
}

/// <summary>Только для тестов UI: настоящий PBKDF2 проверяется в IntegrationTests.</summary>
internal sealed class FakePinHasher : IPinHasher
{
    public string Hash(string pin) => "test:" + pin;

    public bool Verify(string pin, string storedHash) => storedHash == Hash(pin);
}

/// <summary>Сеть недоступна: страницы должны показывать пустое состояние, а не падать.</summary>
internal sealed class OfflineApiClient : MyPlanner.Application.Integration.IJsonApiClient
{
    public Task<MyPlanner.Domain.Common.Result<string>> GetAsync(Uri uri, CancellationToken cancellationToken) =>
        Task.FromResult(MyPlanner.Domain.Common.Result.Fail<string>(new MyPlanner.Domain.Common.DomainError("network.offline", "Нет сети.")));
}

internal sealed class EmptyApiCache : MyPlanner.Application.Integration.IApiResponseCache
{
    public Task<MyPlanner.Domain.Common.Result<MyPlanner.Application.Integration.CachedResponse?>> GetAsync(string key, CancellationToken cancellationToken) =>
        Task.FromResult(MyPlanner.Domain.Common.Result.Ok<MyPlanner.Application.Integration.CachedResponse?>(null));

    public Task<MyPlanner.Domain.Common.Result> SaveAsync(string key, MyPlanner.Application.Integration.CachedResponse response, CancellationToken cancellationToken) =>
        Task.FromResult(MyPlanner.Domain.Common.Result.Ok());
}
