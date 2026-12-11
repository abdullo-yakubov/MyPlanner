using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using MyPlanner.Application;
using MyPlanner.Application.Services;
using MyPlanner.Domain.Settings;
using MyPlanner.Infrastructure;
using MyPlanner.Infrastructure.Persistence;
using MyPlanner.Infrastructure.Security;
using Xunit;

namespace MyPlanner.IntegrationTests;

public sealed class PersistenceTests : IDisposable
{
    private readonly string _databasePath = Path.Combine(Path.GetTempPath(), $"myplanner-test-{Guid.NewGuid():N}.db");

    [Fact]
    public async Task Migration_is_idempotent_and_sets_current_version()
    {
        await using var provider = BuildProvider();
        var migrator = provider.GetRequiredService<SchemaMigrator>();

        await migrator.MigrateAsync(CancellationToken.None);
        await migrator.MigrateAsync(CancellationToken.None);

        Assert.Equal(SchemaMigrator.CurrentSchemaVersion, await ReadSchemaVersionAsync());
    }

    [Fact]
    public async Task Migration_refuses_a_database_newer_than_the_application()
    {
        await ExecuteAsync($"PRAGMA user_version = {SchemaMigrator.CurrentSchemaVersion + 1};");
        await using var provider = BuildProvider();

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => provider.GetRequiredService<SchemaMigrator>().MigrateAsync(CancellationToken.None));
    }

    [Fact]
    public async Task Settings_and_profile_survive_application_restart()
    {
        await using (var first = BuildProvider())
        {
            await first.GetRequiredService<SchemaMigrator>().MigrateAsync(CancellationToken.None);

            var settings = await first.GetRequiredService<SettingsService>()
                .UpdateAsync(ThemeMode.Dark, 15, reducedMotion: true, CancellationToken.None);
            var profile = await first.GetRequiredService<ProfileService>().SaveAsync("Тестовый профиль", CancellationToken.None);

            Assert.True(settings.IsSuccess);
            Assert.True(profile.IsSuccess);
        }

        await using var second = BuildProvider();
        var loadedSettings = await second.GetRequiredService<SettingsService>().GetAsync(CancellationToken.None);
        var loadedProfile = await second.GetRequiredService<ProfileService>().GetAsync(CancellationToken.None);

        Assert.Equal(ThemeMode.Dark, loadedSettings.Value.Theme);
        Assert.Equal(15, loadedSettings.Value.AutoLockMinutes);
        Assert.True(loadedSettings.Value.ReducedMotion);
        Assert.Equal("Тестовый профиль", loadedProfile.Value?.DisplayName);
    }

    [Fact]
    public void Pin_hash_verifies_only_the_original_pin_and_is_salted()
    {
        var hasher = new Pbkdf2PinHasher(100_000);

        var first = hasher.Hash("2580");
        var second = hasher.Hash("2580");

        Assert.NotEqual(first, second);
        Assert.DoesNotContain("2580", first, StringComparison.Ordinal);
        Assert.True(hasher.Verify("2580", first));
        Assert.False(hasher.Verify("2581", first));
        Assert.False(hasher.Verify("2580", "garbage"));
    }

    private ServiceProvider BuildProvider() =>
        new ServiceCollection()
            .AddLogging()
            .AddApplication()
            .AddInfrastructure(_databasePath)
            .BuildServiceProvider();

    private async Task ExecuteAsync(string sql)
    {
        await using var connection = new SqliteConnection($"Data Source={_databasePath}");
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        await command.ExecuteNonQueryAsync();
    }

    private async Task<long> ReadSchemaVersionAsync()
    {
        await using var connection = new SqliteConnection($"Data Source={_databasePath}");
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = "PRAGMA user_version;";
        return (long)(await command.ExecuteScalarAsync())!;
    }

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        File.Delete(_databasePath);
    }
}
