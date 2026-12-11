using System.Reflection;
using Xunit;

namespace MyPlanner.ArchitectureTests;

public sealed class DependencyRuleTests
{
    private static readonly Assembly Domain = typeof(Domain.Common.Result).Assembly;
    private static readonly Assembly ApplicationLayer = typeof(Application.DependencyInjection).Assembly;
    private static readonly Assembly SharedUI = typeof(SharedUI.DependencyInjection).Assembly;

    [Fact]
    public void Domain_depends_only_on_the_base_class_library()
    {
        var foreign = References(Domain)
            .Where(name => !name.StartsWith("System", StringComparison.Ordinal) && name != "netstandard");

        Assert.Empty(foreign);
    }

    [Theory]
    [InlineData("MyPlanner.Infrastructure")]
    [InlineData("MyPlanner.SharedUI")]
    [InlineData("Microsoft.EntityFrameworkCore")]
    [InlineData("Microsoft.Data.Sqlite")]
    [InlineData("Microsoft.AspNetCore")]
    [InlineData("Microsoft.Maui")]
    public void Application_does_not_depend_on_outer_layers(string forbiddenPrefix)
    {
        Assert.DoesNotContain(References(ApplicationLayer), name => name.StartsWith(forbiddenPrefix, StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("MyPlanner.Infrastructure")]
    [InlineData("Microsoft.EntityFrameworkCore")]
    [InlineData("Microsoft.Data.Sqlite")]
    [InlineData("Microsoft.Maui")]
    public void SharedUI_does_not_depend_on_infrastructure_or_platform(string forbiddenPrefix)
    {
        Assert.DoesNotContain(References(SharedUI), name => name.StartsWith(forbiddenPrefix, StringComparison.Ordinal));
    }

    private static IEnumerable<string> References(Assembly assembly) =>
        assembly.GetReferencedAssemblies().Select(reference => reference.Name ?? string.Empty);
}
