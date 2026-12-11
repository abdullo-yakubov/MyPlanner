using Microsoft.EntityFrameworkCore;
using MyPlanner.Application.Abstractions;
using MyPlanner.Domain.Profile;
using MyPlanner.Domain.Settings;

namespace MyPlanner.Infrastructure.Persistence;

/// <summary>Хранилище настроек в SQLite. Контекст создаётся на каждую операцию через фабрику.</summary>
public sealed class SqliteSettingsStore(IDbContextFactory<AppDbContext> contextFactory, TimeProvider timeProvider)
    : ISettingsStore
{
    private const int SingletonId = 1;

    public async Task<AppSettings?> GetAsync(CancellationToken cancellationToken)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        var row = await context.AppSettings
            .AsNoTracking()
            .SingleOrDefaultAsync(x => x.Id == SingletonId, cancellationToken)
            .ConfigureAwait(false);

        if (row is null)
        {
            return null;
        }

        var created = AppSettings.Create((ThemeMode)row.Theme, row.AutoLockMinutes, row.ReducedMotion);
        return created.IsSuccess
            ? created.Value
            : throw new InvalidDataException("В базе сохранены некорректные настройки.");
    }

    public async Task SaveAsync(AppSettings settings, CancellationToken cancellationToken)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        var row = await context.AppSettings
            .SingleOrDefaultAsync(x => x.Id == SingletonId, cancellationToken)
            .ConfigureAwait(false);

        if (row is null)
        {
            row = new AppSettingsRow { Id = SingletonId };
            context.AppSettings.Add(row);
        }

        row.Theme = (int)settings.Theme;
        row.AutoLockMinutes = settings.AutoLockMinutes;
        row.ReducedMotion = settings.ReducedMotion;
        row.UpdatedAtUtc = timeProvider.GetUtcNow();

        await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}

/// <summary>Хранилище локального профиля в SQLite.</summary>
public sealed class SqliteProfileStore(IDbContextFactory<AppDbContext> contextFactory, TimeProvider timeProvider)
    : IProfileStore
{
    private const int SingletonId = 1;

    public async Task<UserProfile?> GetAsync(CancellationToken cancellationToken)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        var row = await context.UserProfiles
            .AsNoTracking()
            .SingleOrDefaultAsync(x => x.Id == SingletonId, cancellationToken)
            .ConfigureAwait(false);

        if (row is null)
        {
            return null;
        }

        var created = UserProfile.Create(row.DisplayName);
        return created.IsSuccess
            ? created.Value
            : throw new InvalidDataException("В базе сохранён некорректный профиль.");
    }

    public async Task SaveAsync(UserProfile profile, CancellationToken cancellationToken)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        var now = timeProvider.GetUtcNow();
        var row = await context.UserProfiles
            .SingleOrDefaultAsync(x => x.Id == SingletonId, cancellationToken)
            .ConfigureAwait(false);

        if (row is null)
        {
            context.UserProfiles.Add(new UserProfileRow
            {
                Id = SingletonId,
                DisplayName = profile.DisplayName,
                CreatedAtUtc = now,
                UpdatedAtUtc = now,
            });
        }
        else
        {
            row.DisplayName = profile.DisplayName;
            row.UpdatedAtUtc = now;
        }

        await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
