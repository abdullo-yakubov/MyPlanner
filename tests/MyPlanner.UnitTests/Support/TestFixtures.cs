namespace MyPlanner.UnitTests.Support;

internal static class TestFixtures
{
    /// <summary>Читает JSON-фикстуру, сохранённую из реального ответа API (копируется в выходной каталог сборки).</summary>
    public static string Read(string fileName) =>
        File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", fileName));
}
