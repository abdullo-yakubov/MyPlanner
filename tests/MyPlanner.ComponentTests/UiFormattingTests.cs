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
}
