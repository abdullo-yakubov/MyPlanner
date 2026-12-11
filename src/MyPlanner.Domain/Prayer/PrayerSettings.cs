using MyPlanner.Domain.Common;

namespace MyPlanner.Domain.Prayer;

/// <summary>Школа расчёта Асра. Определяет тень, от которой считается время Асра.</summary>
public enum AsrSchool
{
    /// <summary>Шафиитская, маликитская, ханбалитская школы (тень = 1× длины предмета).</summary>
    Standard = 0,

    /// <summary>Ханафитская школа (тень = 2× длины предмета).</summary>
    Hanafi = 1,
}

/// <summary>Метод расчёта AlAdhan. Идентификаторы сверены с https://api.aladhan.com/v1/methods.</summary>
public sealed record CalculationMethod(int Id, string Name);

public static class CalculationMethods
{
    /// <summary>Метод по умолчанию. Пользователь должен сверить расписание с местной мечетью (см. docs).</summary>
    public static CalculationMethod Default { get; } = new(3, "Muslim World League");

    public static IReadOnlyList<CalculationMethod> All { get; } =
    [
        new(0, "Shia Ithna-Ashari, Leva Institute, Qum"),
        new(1, "University of Islamic Sciences, Karachi"),
        new(2, "Islamic Society of North America (ISNA)"),
        new(3, "Muslim World League"),
        new(4, "Umm Al-Qura University, Makkah"),
        new(5, "Egyptian General Authority of Survey"),
        new(7, "Institute of Geophysics, University of Tehran"),
        new(8, "Gulf Region"),
        new(9, "Kuwait"),
        new(10, "Qatar"),
        new(11, "Majlis Ugama Islam Singapura, Singapore"),
        new(12, "Union Organization Islamic de France"),
        new(13, "Diyanet Isleri Baskanligi, Turkey (experimental)"),
        new(14, "Spiritual Administration of Muslims of Russia"),
        new(15, "Moonsighting Committee Worldwide"),
        new(16, "Dubai (experimental)"),
        new(17, "Jabatan Kemajuan Islam Malaysia (JAKIM)"),
        new(18, "Tunisia"),
        new(19, "Algeria"),
        new(20, "Kementerian Agama Republik Indonesia"),
        new(21, "Morocco"),
        new(22, "Comunidade Islamica de Lisboa"),
        new(23, "Ministry of Awqaf, Islamic Affairs and Holy Places, Jordan"),
    ];

    public static CalculationMethod? Find(int id) => All.FirstOrDefault(m => m.Id == id);
}

/// <summary>Настройки расчёта намаза: метод, школа Асра и поправки времени в минутах по каждому времени дня.</summary>
public sealed record PrayerSettings
{
    public const int MaxOffsetMinutes = 60;

    private PrayerSettings(int methodId, AsrSchool asrSchool, IReadOnlyDictionary<PrayerName, int> offsetMinutes)
    {
        MethodId = methodId;
        AsrSchool = asrSchool;
        OffsetMinutes = offsetMinutes;
    }

    public int MethodId { get; }

    public AsrSchool AsrSchool { get; }

    public IReadOnlyDictionary<PrayerName, int> OffsetMinutes { get; }

    public static PrayerSettings Default { get; } = new(
        CalculationMethods.Default.Id,
        AsrSchool.Hanafi,
        ZeroOffsets());

    public static Result<PrayerSettings> Create(
        int methodId,
        AsrSchool asrSchool,
        IReadOnlyDictionary<PrayerName, int>? offsetMinutes)
    {
        if (CalculationMethods.Find(methodId) is null)
        {
            return Result.Fail<PrayerSettings>(new DomainError("prayer.method.unknown", "Неизвестный метод расчёта."));
        }

        if (!Enum.IsDefined(asrSchool))
        {
            return Result.Fail<PrayerSettings>(new DomainError("prayer.asr.invalid", "Неизвестная школа расчёта Асра."));
        }

        var offsets = ZeroOffsets();
        if (offsetMinutes is not null)
        {
            foreach (var (name, minutes) in offsetMinutes)
            {
                if (!Enum.IsDefined(name))
                {
                    return Result.Fail<PrayerSettings>(new DomainError("prayer.offset.name", "Неизвестное время намаза."));
                }

                if (minutes is < -MaxOffsetMinutes or > MaxOffsetMinutes)
                {
                    return Result.Fail<PrayerSettings>(new DomainError(
                        "prayer.offset.range",
                        $"Поправка должна быть от -{MaxOffsetMinutes} до +{MaxOffsetMinutes} минут."));
                }

                offsets[name] = minutes;
            }
        }

        return Result.Ok(new PrayerSettings(methodId, asrSchool, offsets));
    }

    private static Dictionary<PrayerName, int> ZeroOffsets() =>
        PrayerNames.DayOrder.ToDictionary(name => name, _ => 0);
}
