using MyPlanner.Domain.Common;

namespace MyPlanner.Application.Records;

/// <summary>Локальное хранилище документов: события, цели, привычки, заметки, дневник, сон, настройки.</summary>
public interface IDocumentStore
{
    Task<IReadOnlyList<T>> ListAsync<T>(CancellationToken cancellationToken)
        where T : class, IDocument;

    /// <summary>Создаёт или заменяет документы одной транзакцией.</summary>
    Task SaveAsync<T>(IReadOnlyList<T> documents, CancellationToken cancellationToken)
        where T : class, IDocument;

    Task DeleteAsync<T>(Guid id, CancellationToken cancellationToken)
        where T : class, IDocument;
}
