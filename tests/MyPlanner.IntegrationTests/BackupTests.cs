using System.Text;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using MyPlanner.Application;
using MyPlanner.Application.Abstractions;
using MyPlanner.Application.Finance;
using MyPlanner.Application.Records;
using MyPlanner.Domain.Finance;
using MyPlanner.Domain.Notes;
using MyPlanner.Infrastructure;
using MyPlanner.Infrastructure.Persistence;
using Xunit;

namespace MyPlanner.IntegrationTests;

public sealed class BackupTests : IDisposable
{
    private const string Password = "test-password-1";
    private const string Secret = "секретная заметка";

    private readonly string _databasePath = Path.Combine(Path.GetTempPath(), $"myplanner-test-{Guid.NewGuid():N}.db");

    [Fact]
    public async Task Restore_returns_the_data_as_it_was_when_the_copy_was_made()
    {
        await using var app = await StartAppAsync();
        var records = app.GetRequiredService<RecordService>();
        var backups = app.GetRequiredService<IBackupService>();
        var ct = CancellationToken.None;
        var kept = Note.Create(Secret, null, DateTimeOffset.UnixEpoch).Value;
        await records.SaveAsync(kept, ct);

        var backup = (await backups.CreateAsync(Password, ct)).Value;
        await records.DeleteAsync<Note>(kept.Id, ct);
        await records.SaveAsync(Note.Create("после копии", null, DateTimeOffset.UnixEpoch).Value, ct);

        var restored = await backups.RestoreAsync(backup, Password, ct);

        Assert.True(restored.IsSuccess);
        Assert.Equal(kept, Assert.Single((await records.ListAsync<Note>(ct)).Value));
        Assert.DoesNotContain(Secret, Encoding.UTF8.GetString(backup), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Wrong_password_damage_and_foreign_files_leave_data_untouched()
    {
        await using var app = await StartAppAsync();
        var records = app.GetRequiredService<RecordService>();
        var backups = app.GetRequiredService<IBackupService>();
        var ct = CancellationToken.None;
        var note = Note.Create(Secret, null, DateTimeOffset.UnixEpoch).Value;
        await records.SaveAsync(note, ct);
        var backup = (await backups.CreateAsync(Password, ct)).Value;

        var damaged = (byte[])backup.Clone();
        damaged[^1] ^= 1;
        var hugeIterations = (byte[])backup.Clone();
        BitConverter.GetBytes(int.MaxValue).CopyTo(hugeIterations, 5);

        Assert.Equal("backup.unreadable", (await backups.RestoreAsync(backup, "other-password", ct)).Error.Code);
        Assert.Equal("backup.unreadable", (await backups.RestoreAsync(damaged, Password, ct)).Error.Code);
        Assert.Equal("backup.format", (await backups.RestoreAsync(hugeIterations, Password, ct)).Error.Code);
        Assert.Equal("backup.format", (await backups.RestoreAsync(new byte[200], Password, ct)).Error.Code);
        Assert.Equal("backup.password", (await backups.CreateAsync("short", ct)).Error.Code);
        Assert.Equal(note, Assert.Single((await records.ListAsync<Note>(ct)).Value));
    }

    [Fact]
    public async Task Account_with_history_is_archived_and_an_unused_one_is_deleted()
    {
        await using var app = await StartAppAsync();
        var records = app.GetRequiredService<RecordService>();
        var finance = app.GetRequiredService<FinanceService>();
        var ct = CancellationToken.None;
        var used = Account.Create("Наличные", AccountType.Cash, 100m).Value;
        var unused = Account.Create("Пустой", AccountType.Bank, 0m).Value;
        await records.SaveAsync(used, ct);
        await records.SaveAsync(unused, ct);
        await records.SaveAsync(
            Transaction.Create(Guid.NewGuid(), TransactionKind.Expense, 0.10m, new(2026, 12, 11), used.Id, null, null, null).Value,
            ct);

        Assert.True((await finance.RemoveAccountAsync(used.Id, ct)).IsSuccess);
        Assert.True((await finance.RemoveAccountAsync(unused.Id, ct)).IsSuccess);

        var book = (await finance.LoadAsync(ct)).Value;
        Assert.True(Assert.Single(book.Accounts).IsArchived);
        Assert.Equal(99.90m, book.Balance(used.Id));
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
