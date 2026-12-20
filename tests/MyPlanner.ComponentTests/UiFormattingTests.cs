using MyPlanner.SharedUI;
using Xunit;

namespace MyPlanner.ComponentTests;

public sealed class UiFormattingTests
{
    [Theory]
    [InlineData(4, "Доброй ночи")]
    [InlineData(5, "Доброе утро")]
    [InlineData(11, "Доброе утро")]
    [InlineData(12, "Добрый день")]
    [InlineData(17, "Добрый день")]
    [InlineData(18, "Добрый вечер")]
    [InlineData(22, "Добрый вечер")]
    [InlineData(23, "Доброй ночи")]
    [InlineData(0, "Доброй ночи")]
    public void Greeting_depends_on_local_hour(int hour, string expected)
    {
        var localNow = new DateTime(2026, 12, 13, hour, 30, 0, DateTimeKind.Unspecified);

        Assert.Equal(expected, Ui.Greeting(localNow));
    }

    [Theory]
    [InlineData(1, "1 день")]
    [InlineData(2, "2 дня")]
    [InlineData(4, "4 дня")]
    [InlineData(5, "5 дней")]
    [InlineData(11, "11 дней")]
    [InlineData(14, "14 дней")]
    [InlineData(21, "21 день")]
    [InlineData(22, "22 дня")]
    [InlineData(112, "112 дней")]
    public void Days_uses_russian_plural_forms(int count, string expected) =>
        Assert.Equal(expected, Ui.Days(count));
}
