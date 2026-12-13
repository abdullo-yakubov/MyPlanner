using MyPlanner.Domain.Planning;

namespace MyPlanner.Application.Planning;

public interface ITaskStore
{
    Task<IReadOnlyList<PlanTask>> GetAllAsync(CancellationToken cancellationToken);

    Task<PlanTask?> GetAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>Атомарно сохраняет и удаляет задачи.</summary>
    Task ApplyAsync(IReadOnlyList<PlanTask> upserts, IReadOnlyList<Guid> deletes, CancellationToken cancellationToken);
}

public interface IFocusStore
{
    Task<FocusSession?> GetActiveAsync(CancellationToken cancellationToken);

    Task<IReadOnlyList<FocusSession>> GetAllAsync(CancellationToken cancellationToken);

    Task SaveAsync(FocusSession session, CancellationToken cancellationToken);
}
