using MyPlanner.Application.Records;
using MyPlanner.Domain.Common;

namespace MyPlanner.ComponentTests;

internal sealed class InMemoryDocumentStore : IDocumentStore
{
    private readonly Dictionary<(Type, Guid), IDocument> _items = [];

    public Task<IReadOnlyList<T>> ListAsync<T>(CancellationToken cancellationToken)
        where T : class, IDocument =>
        Task.FromResult<IReadOnlyList<T>>(_items.Values.OfType<T>().ToArray());

    public Task SaveAsync<T>(IReadOnlyList<T> documents, CancellationToken cancellationToken)
        where T : class, IDocument
    {
        foreach (var document in documents)
        {
            _items[(typeof(T), document.Id)] = document;
        }

        return Task.CompletedTask;
    }

    public Task DeleteAsync<T>(Guid id, CancellationToken cancellationToken)
        where T : class, IDocument
    {
        _items.Remove((typeof(T), id));
        return Task.CompletedTask;
    }
}
