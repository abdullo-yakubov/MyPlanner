using System.Reflection;
using System.Text.Json;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using MyPlanner.Application;
using MyPlanner.Application.Records;
using MyPlanner.Domain.Common;
using MyPlanner.Infrastructure;
using MyPlanner.Infrastructure.Persistence;
using Xunit;

namespace MyPlanner.IntegrationTests;

/// <summary>
/// Все документы хранятся в общей таблице documents как JSON. Тесты проверяют каждый вид документа,
/// включая добавленные в V0.3.0–V1.0.0, без отдельной миграции схемы.
/// </summary>
public sealed class DocumentKindsTests : IDisposable
{
    private readonly string _databasePath = Path.Combine(Path.GetTempPath(), $"myplanner-test-{Guid.NewGuid():N}.db");

    public static TheoryData<string> DocumentTypes()
    {
        var data = new TheoryData<string>();
        foreach (var type in AllDocumentTypes())
        {
            data.Add(type.FullName!);
        }

        return data;
    }

    [Fact]
    public void Domain_has_document_kinds_to_check() => Assert.True(AllDocumentTypes().Length >= 40);

    /// <summary>
    /// Авто-свойство только для чтения, которого нет среди параметров конструктора,
    /// не восстанавливается из JSON: после перезапуска значение молча пропало бы.
    /// </summary>
    [Theory]
    [MemberData(nameof(DocumentTypes))]
    public void Every_stored_property_can_be_read_back(string typeName)
    {
        var type = Resolve(typeName);
        var constructorParameters = type.GetConstructors()
            .SelectMany(c => c.GetParameters())
            .Select(p => p.Name!)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var lost = type.GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Where(p => p.GetMethod is { IsPublic: true } && p.GetIndexParameters().Length == 0)
            .Where(p => IsAutoProperty(type, p))
            .Where(p => p.SetMethod is not { IsPublic: true } && !constructorParameters.Contains(p.Name))
            .Select(p => p.Name)
            .ToArray();

        Assert.Empty(lost);
    }

    /// <summary>
    /// Документ из минимального JSON (как у записи старой версии без новых полей) читается,
    /// сохраняется в SQLite и после перезапуска возвращается без изменений.
    /// </summary>
    [Theory]
    [MemberData(nameof(DocumentTypes))]
    public async Task Every_document_kind_survives_restart(string typeName)
    {
        var type = Resolve(typeName);
        var id = Guid.NewGuid();
        var document = JsonSerializer.Deserialize(MinimalJson(type, id), type);
        Assert.NotNull(document);
        Assert.Equal(id, ((IDocument)document).Id);
        var expected = JsonSerializer.Serialize(document, type);

        await using (var first = await StartAppAsync())
        {
            var list = Array.CreateInstance(type, 1);
            list.SetValue(document, 0);
            await InvokeAsync(first.GetRequiredService<IDocumentStore>(), nameof(IDocumentStore.SaveAsync), type, list);
        }

        await using var second = await StartAppAsync();
        var loaded = (System.Collections.IEnumerable)(await InvokeAsync(
            second.GetRequiredService<IDocumentStore>(), nameof(IDocumentStore.ListAsync), type))!;
        var single = Assert.Single(loaded.Cast<object>());
        Assert.Equal(expected, JsonSerializer.Serialize(single, type));
    }

    private static Type[] AllDocumentTypes() =>
        typeof(IDocument).Assembly.GetTypes()
            .Where(t => t is { IsClass: true, IsAbstract: false } && typeof(IDocument).IsAssignableFrom(t))
            .OrderBy(t => t.FullName, StringComparer.Ordinal)
            .ToArray();

    /// <summary>Только Id и обязательные (required) свойства; остальные поля берутся по умолчанию.</summary>
    private static string MinimalJson(Type type, Guid id)
    {
        var info = JsonSerializerOptions.Default.GetTypeInfo(type);
        var values = new Dictionary<string, object?> { ["Id"] = id };
        foreach (var property in info.Properties.Where(p => p.IsRequired && p.Name != "Id"))
        {
            values[property.Name] = property.PropertyType == typeof(string) ? "x"
                : property.PropertyType.IsValueType ? Activator.CreateInstance(property.PropertyType)
                : null;
        }

        return JsonSerializer.Serialize(values);
    }

    private static Type Resolve(string typeName) => typeof(IDocument).Assembly.GetType(typeName, throwOnError: true)!;

    private static bool IsAutoProperty(Type type, PropertyInfo property) =>
        type.GetField($"<{property.Name}>k__BackingField", BindingFlags.NonPublic | BindingFlags.Instance) is not null;

    private static async Task<object?> InvokeAsync(IDocumentStore store, string method, Type type, params object[] arguments)
    {
        var generic = typeof(IDocumentStore).GetMethod(method)!.MakeGenericMethod(type);
        var task = (Task)generic.Invoke(store, [.. arguments, CancellationToken.None])!;
        await task;
        return task.GetType().GetProperty("Result")?.GetValue(task);
    }

    private async Task<ServiceProvider> StartAppAsync()
    {
        var provider = new ServiceCollection()
            .AddLogging()
            .AddApplication()
            .AddInfrastructure(_databasePath)
            .BuildServiceProvider();
        await provider.GetRequiredService<SchemaMigrator>().MigrateAsync(CancellationToken.None);
        return provider;
    }

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        File.Delete(_databasePath);
    }
}
