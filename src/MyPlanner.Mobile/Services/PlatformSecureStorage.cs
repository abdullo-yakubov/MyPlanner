using ISecureStorage = MyPlanner.Application.Abstractions.ISecureStorage;

namespace MyPlanner.Mobile.Services;

/// <summary>Секреты в системном SecureStorage (Android Keystore).</summary>
internal sealed class PlatformSecureStorage : ISecureStorage
{
    public Task<string?> GetAsync(string key, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return SecureStorage.Default.GetAsync(key);
    }

    public Task SetAsync(string key, string value, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return SecureStorage.Default.SetAsync(key, value);
    }

    public Task RemoveAsync(string key, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        SecureStorage.Default.Remove(key);
        return Task.CompletedTask;
    }
}
