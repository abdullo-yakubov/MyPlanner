using Microsoft.AspNetCore.Components;
using MyPlanner.Domain.Common;

namespace MyPlanner.SharedUI.Components.Base;

/// <summary>Общая обработка ошибок для страниц.</summary>
public abstract class PlannerPage : ComponentBase
{
    protected string? Error { get; set; }

    protected bool Report(Result result)
    {
        ArgumentNullException.ThrowIfNull(result);
        Error = result.IsFailure ? result.Error.Message : null;
        return result.IsSuccess;
    }

    /// <summary>Возвращает список или пустой список с сообщением об ошибке.</summary>
    protected IReadOnlyList<T> OrEmpty<T>(Result<IReadOnlyList<T>> result)
    {
        ArgumentNullException.ThrowIfNull(result);
        if (result.IsFailure)
        {
            Error = result.Error.Message;
            return [];
        }

        return result.Value;
    }
}
