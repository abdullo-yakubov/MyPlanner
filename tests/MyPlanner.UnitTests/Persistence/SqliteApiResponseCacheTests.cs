using System.Globalization;
using Xunit;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using MyPlanner.Application.Integration;
using MyPlanner.Infrastructure.Persistence;

namespace MyPlanner.UnitTests.Persistence;

/// <summary>Проверяет миграцию схемы v2 и кэш API на реальном временном файле SQLite.</summary>
public sealed class SqliteApiResponseCacheTests : IDisposable
{
    private readonly string _databasePath = Path.Combine(Path.GetTempPath(), $"myplanner-test-{Guid.NewGuid():N}.db");
    private readonly string _connectionString;
    private readonly TestDbContextFactory _factory;

    public SqliteApiResponseCacheTests()
    {
        _connectionString = new SqliteConnectionStringBuilder { DataSource = _databasePath }.ToString();
        var options = new DbContextOptionsBuilder<AppDbContext>().UseSqlite(_connectionString).Options;
        _factory = new TestDbContextFactory(options);
    }

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        if (File.Exists(_databasePath))
        {
            File.Delete(_databasePath);
        }
    }

    [Fact]
    public async Task Migration_sets_schema_version_and_creates_api_cache_table()
    {
        await new SchemaMigrator(_factory, NullLogger<SchemaMigrator>.Instance).MigrateAsync(CancellationToken.None);

        await using var connection = new SqliteConnection(_connectionString);
        await connection.OpenAsync();
        var version = Convert.ToInt32(await Scalar(connection, "PRAGMA user_version;"), CultureInfo.InvariantCulture);
        var tableCount = Convert.ToInt32(await Scalar(connection,
            "SELECT COUNT(*) FROM sqlite_master WHERE type = 'table' AND name = 'api_cache';"), CultureInfo.InvariantCulture);

        Assert.Equal(SchemaMigrator.CurrentSchemaVersion, version);
        Assert.Equal(1, tableCount);
    }

    [Fact]
    public async Task Saved_response_is_read_back_with_same_body_and_fetch_time()
    {
        await MigrateAsync();
        var cache = new SqliteApiResponseCache(_factory);
        var fetchedAt = new DateTimeOffset(2026, 12, 11, 10, 0, 0, TimeSpan.Zero);

        var save = await cache.SaveAsync("weather:dushanbe", new CachedResponse("{\"a\":1}", fetchedAt), CancellationToken.None);
        var read = await cache.GetAsync("weather:dushanbe", CancellationToken.None);

        Assert.True(save.IsSuccess);
        Assert.True(read.IsSuccess);
        Assert.Equal("{\"a\":1}", read.Value!.Body);
        Assert.Equal(fetchedAt, read.Value.FetchedAt);
    }

    [Fact]
    public async Task Saving_same_key_overwrites_previous_response()
    {
        await MigrateAsync();
        var cache = new SqliteApiResponseCache(_factory);
        var first = new DateTimeOffset(2026, 12, 11, 10, 0, 0, TimeSpan.Zero);
        var second = first.AddHours(1);

        await cache.SaveAsync("k", new CachedResponse("old", first), CancellationToken.None);
        await cache.SaveAsync("k", new CachedResponse("new", second), CancellationToken.None);
        var read = await cache.GetAsync("k", CancellationToken.None);

        Assert.Equal("new", read.Value!.Body);
        Assert.Equal(second, read.Value.FetchedAt);
    }

    [Fact]
    public async Task Concurrent_saves_of_new_key_do_not_fail()
    {
        // Регрессия: карточка «Сегодня» и планировщик напоминаний одновременно кэшировали один месяц намаза,
        // оба видели «нет строки», и второй INSERT падал на UNIQUE, обрывая экран.
        await MigrateAsync();
        var cache = new SqliteApiResponseCache(_factory);
        var fetchedAt = new DateTimeOffset(2026, 12, 11, 10, 0, 0, TimeSpan.Zero);

        var saves = await Task.WhenAll(Enumerable.Range(0, 20).Select(i => Task.Run(() =>
            cache.SaveAsync("prayer:month", new CachedResponse($"body-{i}", fetchedAt.AddMinutes(i)), CancellationToken.None))));
        var read = await cache.GetAsync("prayer:month", CancellationToken.None);

        Assert.All(saves, s => Assert.True(s.IsSuccess));
        Assert.StartsWith("body-", read.Value!.Body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Missing_key_returns_null_value_without_error()
    {
        await MigrateAsync();
        var cache = new SqliteApiResponseCache(_factory);

        var read = await cache.GetAsync("absent", CancellationToken.None);

        Assert.True(read.IsSuccess);
        Assert.Null(read.Value);
    }

    private async Task MigrateAsync() =>
        await new SchemaMigrator(_factory, NullLogger<SchemaMigrator>.Instance).MigrateAsync(CancellationToken.None);

    private static async Task<object?> Scalar(SqliteConnection connection, string sql)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        return await command.ExecuteScalarAsync();
    }

    private sealed class TestDbContextFactory(DbContextOptions<AppDbContext> options) : IDbContextFactory<AppDbContext>
    {
        public AppDbContext CreateDbContext() => new(options);
    }
}
