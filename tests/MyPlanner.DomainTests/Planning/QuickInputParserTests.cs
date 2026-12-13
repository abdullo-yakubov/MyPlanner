using MyPlanner.Domain.Planning;
using Xunit;

namespace MyPlanner.DomainTests.Planning;

public sealed class QuickInputParserTests
{
    // Пятница.
    private static readonly DateOnly Today = new(2026, 12, 11);

    [Fact]
    public void Parses_all_supported_markers()
    {
        var draft = Parse("Позвонить маме завтра в 18:00 #семья @Дом !высокий 15 мин");

        Assert.Equal("Позвонить маме", draft.Title);
        Assert.Equal(Today.AddDays(1), draft.DueDate);
        Assert.Equal(new TimeOnly(18, 0), draft.DueTime);
        Assert.Equal(["семья"], draft.Tags);
        Assert.Equal("Дом", draft.Project);
        Assert.Equal(PlanPriority.High, draft.Priority);
        Assert.Equal(15, draft.EstimateMinutes);
    }

    [Theory]
    [InlineData("Отчёт сегодня", "2026-12-11")]
    [InlineData("Отчёт послезавтра", "2026-12-13")]
    [InlineData("Отчёт через 3 дня", "2026-12-14")]
    [InlineData("Отчёт в понедельник", "2026-12-14")]
    [InlineData("Отчёт в пятницу", "2026-12-18")]
    [InlineData("Отчёт 31.12", "2026-12-31")]
    [InlineData("Отчёт 05.01", "2027-01-05")]
    public void Parses_dates(string input, string expected)
    {
        var draft = Parse(input);

        Assert.Equal("Отчёт", draft.Title);
        Assert.Equal(DateOnly.Parse(expected, System.Globalization.CultureInfo.InvariantCulture), draft.DueDate);
    }

    [Fact]
    public void Recurrence_without_date_starts_today()
    {
        var draft = Parse("Зарядка каждый день 2 часа");

        Assert.Equal("Зарядка", draft.Title);
        Assert.Equal(RecurrenceFrequency.Daily, draft.Recurrence?.Frequency);
        Assert.Equal(Today, draft.DueDate);
        Assert.Equal(120, draft.EstimateMinutes);
    }

    [Theory]
    [InlineData("Прочитать главу 31.02")]
    [InlineData("Купить завтрак")]
    [InlineData("Разобрать C# примеры")]
    public void Unrecognised_text_stays_in_the_title(string input)
    {
        var draft = Parse(input);

        Assert.Equal(input, draft.Title);
        Assert.Null(draft.DueDate);
        Assert.Empty(draft.Tags);
    }

    [Fact]
    public void Input_with_only_markers_is_rejected()
    {
        Assert.Equal("task.title.empty", QuickInputParser.Parse("завтра #дом", Today).Error.Code);
    }

    private static TaskDraft Parse(string input)
    {
        var result = QuickInputParser.Parse(input, Today);
        Assert.True(result.IsSuccess);
        return result.Value;
    }
}
