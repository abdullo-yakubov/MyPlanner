using Bunit;
using Xunit;

namespace MyPlanner.ComponentTests;

public sealed class ChartComponentTests : BunitContext
{
    [Fact]
    public void Bar_chart_highlights_the_peak_and_labels_values_without_turning_gaps_into_zero()
    {
        var chart = Render<BarChart>(p => p
            .Add(c => c.Label, "Задачи")
            .Add(c => c.Points, [new ChartPoint("Пн", 2), new ChartPoint("Вт", null), new ChartPoint("Ср", 4)]));

        var peak = Assert.Single(chart.FindAll(".chart-bars__column--peak"));
        Assert.Equal("Ср: 4", peak.GetAttribute("title"));
        Assert.Equal(["2", "4"], chart.FindAll(".chart-bars__value").Select(v => v.TextContent));
        Assert.Contains("Вт: нет данных", chart.Find("[role=img]").GetAttribute("aria-label"), StringComparison.Ordinal);
        Assert.Equal("height: 50%", chart.FindAll(".chart-bars__fill")[0].GetAttribute("style"));
    }

    [Fact]
    public void Bar_chart_hides_value_labels_when_there_are_many_columns()
    {
        var points = Enumerable.Range(1, ChartData.MaxLabelledColumns + 1).Select(i => new ChartPoint($"{i}", i)).ToArray();

        var chart = Render<BarChart>(p => p.Add(c => c.Label, "Год").Add(c => c.Points, points));

        Assert.Empty(chart.FindAll(".chart-bars__value"));
    }

    [Fact]
    public void Line_charts_on_one_page_use_distinct_gradient_ids()
    {
        ChartPoint[] points = [new("Пн", 1), new("Вт", 3)];

        var first = Render<LineChart>(p => p.Add(c => c.Label, "А").Add(c => c.Points, points));
        var second = Render<LineChart>(p => p.Add(c => c.Label, "Б").Add(c => c.Points, points));

        var firstId = first.Find("linearGradient").Id;
        Assert.NotEqual(firstId, second.Find("linearGradient").Id);
        Assert.Equal($"url(#{firstId})", first.Find(".chart-line__area").GetAttribute("fill"));
        Assert.Single(first.FindAll(".chart-line__dot"));
    }

    [Fact]
    public void Line_chart_without_values_shows_the_empty_state()
    {
        var chart = Render<LineChart>(p => p
            .Add(c => c.Label, "Сон")
            .Add(c => c.Points, [new ChartPoint("Пн", null)]));

        Assert.Equal("Нет данных за период.", chart.Find("p").TextContent);
        Assert.Empty(chart.FindAll("svg"));
    }

    [Fact]
    public void Donut_chart_shows_the_total_in_the_centre()
    {
        var chart = Render<DonutChart>(p => p
            .Add(c => c.Label, "Фокус")
            .Add(c => c.Slices, [new ChartSlice("Работа", 30), new ChartSlice("Учёба", 10)]));

        Assert.Equal("40", chart.Find(".chart-donut__center strong").TextContent);
        Assert.Equal(2, chart.FindAll(".chart-donut__slice").Count);
        Assert.Contains("75%", chart.FindAll(".chart-legend__value")[0].TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public void Progress_ring_marks_completion()
    {
        var ring = Render<ProgressRing>(p => p.Add(c => c.Label, "Цели").Add(c => c.Value, 3).Add(c => c.Max, 3));

        Assert.Contains("chart-ring--done", ring.Find("figure").ClassName, StringComparison.Ordinal);
        Assert.Equal("100%", ring.Find(".chart-ring__percent").TextContent);
        Assert.Equal("Цели: 3 из 3", ring.Find("svg").GetAttribute("aria-label"));
    }

    [Fact]
    public void Stat_tile_renders_value_label_and_hint()
    {
        var tile = Render<StatTile>(p => p
            .Add(c => c.Label, "Сон в среднем")
            .Add(c => c.Value, "7 ч")
            .Add(c => c.Hint, "дней с записью: 5")
            .Add(c => c.Tone, "sky"));

        Assert.Equal("7 ч", tile.Find(".stat__value").TextContent);
        Assert.Equal("дней с записью: 5", tile.Find(".stat__hint").TextContent);
        Assert.Contains("tone-sky", tile.Find(".stat").ClassName, StringComparison.Ordinal);
    }
}
