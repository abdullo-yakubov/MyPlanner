using MyPlanner.Domain.Common;

namespace MyPlanner.Domain.Finance;

public enum AccountType
{
    Cash = 0,
    Bank = 1,
    Savings = 2,
}

/// <summary>Счёт. Остаток не хранится: он всегда вычисляется по операциям, поэтому не расходится с историей.</summary>
public sealed record Account : IDocument
{
    public required Guid Id { get; init; }

    public required string Name { get; init; }

    public AccountType Type { get; init; }

    public decimal OpeningBalance { get; init; }

    public bool IsArchived { get; init; }

    public static Result<Account> Create(string? name, AccountType type, decimal openingBalance)
    {
        var checkedName = Money.CheckName(name);
        if (checkedName.IsFailure)
        {
            return Result.Fail<Account>(checkedName.Error);
        }

        if (!Enum.IsDefined(type) || Math.Abs(openingBalance) > Money.MaxAmount || !Money.HasValidScale(openingBalance))
        {
            return Result.Fail<Account>(new DomainError("finance.account", "Проверьте тип счёта и начальный остаток."));
        }

        return Result.Ok(new Account
        {
            Id = Guid.NewGuid(),
            Name = checkedName.Value,
            Type = type,
            OpeningBalance = openingBalance,
        });
    }
}

/// <summary>Категория дохода или расхода. Подкатегория ссылается на родителя; глубина — один уровень.</summary>
public sealed record Category : IDocument
{
    public required Guid Id { get; init; }

    public required string Name { get; init; }

    public Guid? ParentId { get; init; }

    public bool IsIncome { get; init; }

    public bool IsArchived { get; init; }

    /// <summary>Встроенные категории. Идентификаторы постоянны, в базу они не записываются.</summary>
    public static IReadOnlyList<Category> BuiltIn { get; } = CreateBuiltIn();

    public static Result<Category> Create(string? name, bool isIncome, Category? parent)
    {
        var checkedName = Money.CheckName(name);
        if (checkedName.IsFailure)
        {
            return Result.Fail<Category>(checkedName.Error);
        }

        if (parent is not null && (parent.ParentId is not null || parent.IsIncome != isIncome))
        {
            return Result.Fail<Category>(new DomainError(
                "finance.category.parent",
                "Подкатегорию можно создать только в категории того же типа и первого уровня."));
        }

        return Result.Ok(new Category
        {
            Id = Guid.NewGuid(),
            Name = checkedName.Value,
            IsIncome = isIncome,
            ParentId = parent?.Id,
        });
    }

    private static Category[] CreateBuiltIn()
    {
        string[] expenses = ["Продукты", "Транспорт", "Жильё", "Связь и интернет", "Подписки и сервисы", "Здоровье", "Образование", "Одежда", "Развлечения", "Прочие расходы"];
        string[] incomes = ["Зарплата", "Подработка", "Подарки", "Прочие доходы"];

        return expenses.Select(name => BuiltInCategory(name, false))
            .Concat(incomes.Select(name => BuiltInCategory(name, true)))
            .ToArray();
    }

    private static Category BuiltInCategory(string name, bool isIncome) =>
        new() { Id = StableId.From($"category:{name}"), Name = name, IsIncome = isIncome };
}
