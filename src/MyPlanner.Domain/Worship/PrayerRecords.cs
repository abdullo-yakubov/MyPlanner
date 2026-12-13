using MyPlanner.Domain.Common;
using MyPlanner.Domain.Location;
using MyPlanner.Domain.Prayer;

namespace MyPlanner.Domain.Worship;

/// <summary>Выбор города и параметров расчёта намаза. Город используется и для прогноза погоды.</summary>
public sealed record ConnectedPreferences : IDocument
{
    public static readonly Guid SingleId = StableId.From("connected-preferences");

    public Guid Id { get; init; } = SingleId;

    public string CityCode { get; init; } = CityCatalog.DefaultCode;

    public int MethodId { get; init; } = CalculationMethods.Default.Id;

    public AsrSchool AsrSchool { get; init; } = AsrSchool.Hanafi;

    public IReadOnlyDictionary<PrayerName, int> Offsets { get; init; } = new Dictionary<PrayerName, int>();

    /// <summary>Время намазов по расписанию местной мечети — для сравнения с расчётом.</summary>
    public IReadOnlyDictionary<PrayerName, TimeOnly> MosqueTimes { get; init; } = new Dictionary<PrayerName, TimeOnly>();

    public City City => CityCatalog.FindOrDefault(CityCode);

    /// <summary>Повреждённые настройки не должны ломать расписание, поэтому вместо ошибки берутся значения по умолчанию.</summary>
    public PrayerSettings ToSettings()
    {
        var settings = PrayerSettings.Create(MethodId, AsrSchool, Offsets);
        return settings.IsSuccess ? settings.Value : PrayerSettings.Default;
    }
}

/// <summary>Ручные времена одного дня. Хранятся отдельно от кэша API, поэтому обновление расписания их не затирает.</summary>
public sealed record PrayerOverride : IDocument
{
    public required Guid Id { get; init; }

    public required DateOnly Date { get; init; }

    public IReadOnlyDictionary<PrayerName, TimeOnly> Times { get; init; } = new Dictionary<PrayerName, TimeOnly>();

    public static PrayerOverride Empty(DateOnly date) => new() { Id = StableId.ForDate(date), Date = date };

    public PrayerOverride With(PrayerName name, TimeOnly? time)
    {
        var times = Times.ToDictionary(p => p.Key, p => p.Value);
        if (time is { } value)
        {
            times[name] = value;
        }
        else
        {
            times.Remove(name);
        }

        return this with { Times = times };
    }
}

/// <summary>Отметки о совершённых намазах. Это личный дневник, а не оценка: баллы не начисляются.</summary>
public sealed record PrayerLog : IDocument
{
    public required Guid Id { get; init; }

    public required DateOnly Date { get; init; }

    public IReadOnlyList<PrayerName> Completed { get; init; } = [];

    public static PrayerLog Empty(DateOnly date) => new() { Id = StableId.ForDate(date), Date = date };

    public PrayerLog Toggle(PrayerName name) => this with
    {
        Completed = Completed.Contains(name) ? Completed.Where(n => n != name).ToArray() : [.. Completed, name],
    };
}

/// <summary>Расхождение расписания мечети с расчётным временем. Положительное значение — в мечети позже.</summary>
public sealed record MosqueDifference(PrayerName Name, TimeOnly Calculated, TimeOnly Mosque, int Minutes);

public static class MosqueComparison
{
    public static IReadOnlyList<MosqueDifference> Compare(
        IReadOnlyDictionary<PrayerName, TimeOnly> calculated,
        IReadOnlyDictionary<PrayerName, TimeOnly> mosque)
    {
        ArgumentNullException.ThrowIfNull(calculated);
        ArgumentNullException.ThrowIfNull(mosque);

        return PrayerNames.DayOrder
            .Where(name => calculated.ContainsKey(name) && mosque.ContainsKey(name))
            .Select(name => new MosqueDifference(
                name,
                calculated[name],
                mosque[name],
                (int)(mosque[name].ToTimeSpan() - calculated[name].ToTimeSpan()).TotalMinutes))
            .ToArray();
    }
}
