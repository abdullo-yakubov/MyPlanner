using System.Collections.Concurrent;
using MyPlanner.Application.Abstractions;

namespace MyPlanner.WebPreview;

internal sealed class PreviewSecureStorage : ISecureStorage
{
    private readonly ConcurrentDictionary<string, string> _values = new();

    public Task<string?> GetAsync(string key, CancellationToken cancellationToken) =>
        Task.FromResult(_values.TryGetValue(key, out var value) ? value : null);

    public Task SetAsync(string key, string value, CancellationToken cancellationToken)
    {
        _values[key] = value;
        return Task.CompletedTask;
    }

    public Task RemoveAsync(string key, CancellationToken cancellationToken)
    {
        _values.TryRemove(key, out _);
        return Task.CompletedTask;
    }
}

internal sealed class PreviewConnectivity : IConnectivityService
{
    public bool IsOnline => true;
}
