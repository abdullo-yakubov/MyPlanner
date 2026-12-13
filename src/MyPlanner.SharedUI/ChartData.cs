using System.Globalization;

namespace MyPlanner.SharedUI;

/// <summary>Точка графика. Value = null — данных нет, это не ноль.</summary>
public sealed record ChartPoint(string Label, double? Value);

public sealed record ChartSlice(string Label, double Value);

public sealed record StackColumn(string Label, IReadOnlyList<double> Values);

public static class ChartData
{
    private const int Colors = 6;

    /// <summary>Число для атрибутов SVG и CSS: всегда с точкой, независимо от языка устройства.</summary>
    public static string N(double value) => value.ToString("0.##", CultureInfo.InvariantCulture);

    public static string Color(int index) => FormattableString.Invariant($"var(--chart-{(index % Colors) + 1})");

    /// <summary>Текстовое описание значений для экранных дикторов.</summary>
    public static string Describe(IEnumerable<ChartPoint> points, Func<double, string> format) =>
        string.Join("; ", points.Select(p => $"{p.Label}: {(p.Value is { } v ? format(v) : "нет данных")}"));
}
