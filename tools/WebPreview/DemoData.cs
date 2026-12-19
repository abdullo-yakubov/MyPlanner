using MyPlanner.Application.Planning;
using MyPlanner.Application.Records;
using MyPlanner.Domain.Common;
using MyPlanner.Domain.Finance;
using MyPlanner.Domain.Fitness;
using MyPlanner.Domain.Goals;
using MyPlanner.Domain.Habits;
using MyPlanner.Domain.Planning;
using MyPlanner.Domain.Sleep;
using MyPlanner.Domain.Study;
using MyPlanner.Domain.Time;

namespace MyPlanner.WebPreview;

/// <summary>
/// Демо-данные для предпросмотра графиков: ~4 месяца задач, фокуса, сна, привычек, тренировок и финансов.
/// Генератор детерминированный (фиксированное зерно), данные создаются только через доменные фабрики.
/// </summary>
internal static class DemoData
{
    private const int Days = 120;

    public static async Task SeedAsync(IServiceProvider services, CancellationToken ct)
    {
        using var scope = services.CreateScope();
        var provider = scope.ServiceProvider;
        var taskStore = provider.GetRequiredService<ITaskStore>();
        if ((await taskStore.GetAllAsync(ct)).Count > 0)
        {
            return;
        }

        var records = provider.GetRequiredService<RecordService>();
        var focusStore = provider.GetRequiredService<IFocusStore>();
        var nowUtc = provider.GetRequiredService<TimeProvider>().GetUtcNow();
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(nowUtc, AppTimeZone.Zone).DateTime);
        var start = today.AddDays(-Days + 1);
        var random = new Random(42);

        await taskStore.ApplyAsync(Tasks(random, start, today, nowUtc), [], ct);

        foreach (var session in Focus(random, start, today))
        {
            await focusStore.SaveAsync(session, ct);
        }

        await Save(records.SaveManyAsync(Study(random, start, today), ct));
        await Save(records.SaveManyAsync(Sleep(random, start, today), ct));
        await Save(records.SaveManyAsync(Habits(random, start, today), ct));
        await Save(records.SaveManyAsync(Goals(today), ct));
        await SeedFitnessAsync(records, random, start, today, ct);
        await SeedFinanceAsync(records, random, start, today, ct);
    }

    private static PlanTask[] Tasks(Random random, DateOnly start, DateOnly today, DateTimeOffset nowUtc)
    {
        string[] projects = ["MyPlanner", "Учёба", "Дом"];
        string[] titles = ["Разобрать почту", "Написать тесты", "Прочитать главу", "Код-ревью", "Купить продукты", "Позвонить родителям", "Подготовить отчёт", "Повторить конспект"];
        var tasks = new List<PlanTask>();

        for (var date = start; date <= today; date = date.AddDays(1))
        {
            var weekend = date.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday;
            var count = random.Next(weekend ? 0 : 2, weekend ? 4 : 8);
            for (var i = 0; i < count; i++)
            {
                var draft = new TaskDraft
                {
                    Title = titles[random.Next(titles.Length)],
                    Project = projects[random.Next(projects.Length)],
                    Priority = (PlanPriority)random.Next(0, 4),
                    DueDate = date,
                    EstimateMinutes = random.Next(1, 5) * 15,
                };
                var created = Local(date, 8, 0).AddDays(-1);
                var task = Ok(PlanTask.Create(draft, created));
                var completedAt = Local(date, random.Next(9, 21), random.Next(0, 60));
                // Незакрытыми остаются только задачи последней недели, иначе «Сегодня» показывает десятки просроченных.
                var done = random.NextDouble() < 0.8 || date == today || date < today.AddDays(-7);
                tasks.Add(done && completedAt <= nowUtc ? Ok(task.Complete(date, completedAt)).Completed : task);
            }
        }

        // Несколько открытых задач со сроком на эту неделю — для кольца «Задачи со сроком».
        for (var i = 1; i <= 4; i++)
        {
            tasks.Add(Ok(PlanTask.Create(new TaskDraft { Title = $"Запланированная задача {i}", DueDate = today.AddDays(i % 3), Project = "MyPlanner" }, nowUtc)));
        }

        return [.. tasks];
    }

    private static IEnumerable<FocusSession> Focus(Random random, DateOnly start, DateOnly today)
    {
        string[] categories = ["Работа", "Работа", "Учёба", "Чтение", FocusSession.BreakCategory];
        for (var date = start; date <= today; date = date.AddDays(1))
        {
            var sessions = random.Next(1, 5);
            for (var i = 0; i < sessions; i++)
            {
                var minutes = random.Next(2, 9) * 10;
                yield return Ok(FocusSession.Manual(null, categories[random.Next(categories.Length)], minutes, Local(date, 9 + (i * 3), 0)));
            }
        }
    }

    private static StudySession[] Study(Random random, DateOnly start, DateOnly today)
    {
        var list = new List<StudySession>();
        for (var date = start; date <= today; date = date.AddDays(1))
        {
            if (random.NextDouble() < 0.7)
            {
                list.Add(Ok(StudySession.Create(date, "C# и .NET", random.Next(3, 10) * 10, isProgramming: true)));
            }

            if (random.NextDouble() < 0.4)
            {
                list.Add(Ok(StudySession.Create(date, "Английский", random.Next(2, 6) * 10, isProgramming: false)));
            }
        }

        return [.. list];
    }

    private static SleepEntry[] Sleep(Random random, DateOnly start, DateOnly today)
    {
        var list = new List<SleepEntry>();
        for (var date = start; date <= today; date = date.AddDays(1))
        {
            if (random.NextDouble() < 0.9)
            {
                var bed = new TimeOnly(22, 0).AddMinutes(random.Next(0, 150));
                var wake = new TimeOnly(5, 30).AddMinutes(random.Next(0, 120));
                list.Add(Ok(SleepEntry.Create(date, bed, wake)));
            }
        }

        return [.. list];
    }

    private static Habit[] Habits(Random random, DateOnly start, DateOnly today)
    {
        DayOfWeek[] everyDay = [.. Enum.GetValues<DayOfWeek>()];
        (string Title, double Rate)[] specs = [("Зарядка", 0.75), ("Чтение 20 минут", 0.6), ("Без сладкого", 0.5)];
        return specs.Select(spec =>
        {
            var habit = Ok(Habit.Create(spec.Title, false, everyDay, start));
            for (var date = start; date <= today; date = date.AddDays(1))
            {
                if (random.NextDouble() < spec.Rate)
                {
                    habit = Ok(habit.Toggle(date, today));
                }
            }

            return habit;
        }).ToArray();
    }

    private static Goal[] Goals(DateOnly today) =>
    [
        Ok(Goal.Create("Задачи по MyPlanner", GoalPeriod.Week, today, 12, "MyPlanner")),
        Ok(Goal.Create("Учебные задачи", GoalPeriod.Month, today, 30, "Учёба")),
        Ok(Goal.Create("Домашние дела", GoalPeriod.Week, today, 5, "Дом")),
    ];

    private static async Task SeedFitnessAsync(RecordService records, Random random, DateOnly start, DateOnly today, CancellationToken ct)
    {
        var squat = Ok(Exercise.Create("Приседания", ExerciseKind.Strength));
        var run = Ok(Exercise.Create("Бег", ExerciseKind.Cardio));
        await Save(records.SaveManyAsync<Exercise>([squat, run], ct));

        var workouts = new List<Workout>();
        for (var date = start; date <= today; date = date.AddDays(1))
        {
            if (date.DayOfWeek is not (DayOfWeek.Monday or DayOfWeek.Wednesday or DayOfWeek.Friday) || random.NextDouble() < 0.15)
            {
                continue;
            }

            var workout = Ok(Workout.Create(date, date.DayOfWeek == DayOfWeek.Wednesday ? "Кардио" : "Силовая"));
            for (var i = 0; i < 3; i++)
            {
                workout = Ok(workout.AddSet(new WorkoutSet(Guid.NewGuid(), squat.Id, random.Next(8, 15), 40 + random.Next(0, 6) * 5, null, null)));
            }

            workout = Ok(workout.AddSet(new WorkoutSet(Guid.NewGuid(), run.Id, null, null, random.Next(15, 40), 2 + random.Next(0, 4))));
            workouts.Add(workout);
        }

        await Save(records.SaveManyAsync(workouts, ct));
    }

    private static async Task SeedFinanceAsync(RecordService records, Random random, DateOnly start, DateOnly today, CancellationToken ct)
    {
        var card = Ok(Account.Create("Карта", AccountType.Bank, 3000m));
        var cash = Ok(Account.Create("Наличные", AccountType.Cash, 500m));
        var salary = Ok(Category.Create("Зарплата", true, null));
        Category[] expenses =
        [
            Ok(Category.Create("Продукты", false, null)),
            Ok(Category.Create("Транспорт", false, null)),
            Ok(Category.Create("Кафе", false, null)),
            Ok(Category.Create("Связь", false, null)),
        ];
        await Save(records.SaveManyAsync<Account>([card, cash], ct));
        await Save(records.SaveManyAsync<Category>([salary, .. expenses], ct));
        await Save(records.SaveManyAsync<Budget>([Ok(Budget.Create(null, 4500m)), Ok(Budget.Create(expenses[0].Id, 1800m))], ct));

        var transactions = new List<Transaction>();
        var savings = Ok(SavingsGoal.Create("Ноутбук", 12000m, null, today.AddMonths(6)));
        for (var date = start; date <= today; date = date.AddDays(1))
        {
            if (date.Day is 1 or 15)
            {
                transactions.Add(Ok(Transaction.Create(Guid.NewGuid(), TransactionKind.Income, 3200m, date, card.Id, null, salary.Id, "Зарплата")));
                savings = Ok(savings.Contribute(Guid.NewGuid(), 150m + random.Next(0, 4) * 50m, date));
            }

            var purchases = random.Next(0, 4);
            for (var i = 0; i < purchases; i++)
            {
                var category = expenses[random.Next(expenses.Length)];
                var amount = Math.Round((decimal)(random.NextDouble() * 140 + 10), 2);
                var account = random.NextDouble() < 0.7 ? card.Id : cash.Id;
                transactions.Add(Ok(Transaction.Create(Guid.NewGuid(), TransactionKind.Expense, amount, date, account, null, category.Id, null)));
            }
        }

        await Save(records.SaveManyAsync(transactions, ct));
        await Save(records.SaveAsync(savings, ct));
    }

    private static DateTimeOffset Local(DateOnly date, int hour, int minute)
    {
        var local = date.ToDateTime(new TimeOnly(hour, minute));
        return new DateTimeOffset(local, AppTimeZone.Zone.GetUtcOffset(local));
    }

    private static T Ok<T>(Result<T> result) =>
        result.IsSuccess ? result.Value : throw new InvalidOperationException($"Демо-данные: {result.Error.Message}");

    private static async Task Save(Task<Result> operation)
    {
        var result = await operation;
        if (result.IsFailure)
        {
            throw new InvalidOperationException($"Демо-данные: {result.Error.Message}");
        }
    }
}
