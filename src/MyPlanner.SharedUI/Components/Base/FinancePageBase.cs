using Microsoft.AspNetCore.Components;
using MyPlanner.Application.Finance;
using MyPlanner.Application.Records;
using MyPlanner.Domain.Common;
using MyPlanner.Domain.Finance;

namespace MyPlanner.SharedUI.Components.Base;

/// <summary>Общая загрузка данных для страниц финансов.</summary>
public abstract class FinancePageBase : PlannerPage
{
    [Inject]
    protected FinanceService Finance { get; set; } = default!;

    [Inject]
    protected RecordService Records { get; set; } = default!;

    [Inject]
    protected TimeProvider Clock { get; set; } = default!;

    protected FinanceBook? Book { get; private set; }

    protected DateOnly Today => DateOnly.FromDateTime(Ui.LocalNow(Clock));

    protected override Task OnInitializedAsync() => ReloadAsync();

    protected async Task ReloadAsync()
    {
        var result = await Finance.LoadAsync(CancellationToken.None);
        if (result.IsSuccess)
        {
            Book = result.Value;
        }
        else
        {
            Error = result.Error.Message;
        }
    }

    /// <summary>Выполняет изменение, показывает ошибку и перечитывает данные.</summary>
    protected async Task<bool> ApplyAsync(Task<Result> operation)
    {
        ArgumentNullException.ThrowIfNull(operation);
        var ok = Report(await operation);
        await ReloadAsync();
        return ok;
    }

    protected string Amount(decimal value) => FinanceUi.Amount(value, Book?.Settings);
}
