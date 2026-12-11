using Microsoft.EntityFrameworkCore;

namespace MyPlanner.Infrastructure.Persistence;

/// <summary>Контекст локальной SQLite-базы. Схема создаётся и меняется только через <see cref="SchemaMigrator"/>.</summary>
public sealed class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)
{
    public DbSet<AppSettingsRow> AppSettings => Set<AppSettingsRow>();

    public DbSet<UserProfileRow> UserProfiles => Set<UserProfileRow>();

    public DbSet<ApiCacheRow> ApiCache => Set<ApiCacheRow>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<ApiCacheRow>(entity =>
        {
            entity.ToTable("api_cache");
            entity.HasKey(x => x.CacheKey);
            entity.Property(x => x.CacheKey).HasColumnName("cache_key");
            entity.Property(x => x.Body).HasColumnName("body");
            entity.Property(x => x.FetchedAtUtc).HasColumnName("fetched_at_utc");
        });

        modelBuilder.Entity<AppSettingsRow>(entity =>
        {
            entity.ToTable("app_settings");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Id).HasColumnName("id");
            entity.Property(x => x.Theme).HasColumnName("theme");
            entity.Property(x => x.AutoLockMinutes).HasColumnName("auto_lock_minutes");
            entity.Property(x => x.ReducedMotion).HasColumnName("reduced_motion");
            entity.Property(x => x.UpdatedAtUtc).HasColumnName("updated_at_utc");
        });

        modelBuilder.Entity<UserProfileRow>(entity =>
        {
            entity.ToTable("user_profile");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Id).HasColumnName("id");
            entity.Property(x => x.DisplayName).HasColumnName("display_name").HasMaxLength(50);
            entity.Property(x => x.CreatedAtUtc).HasColumnName("created_at_utc");
            entity.Property(x => x.UpdatedAtUtc).HasColumnName("updated_at_utc");
        });
    }
}

/// <summary>Строка настроек. Всегда одна строка с id = 1.</summary>
public sealed class AppSettingsRow
{
    public int Id { get; set; }

    public int Theme { get; set; }

    public int AutoLockMinutes { get; set; }

    public bool ReducedMotion { get; set; }

    public DateTimeOffset UpdatedAtUtc { get; set; }
}

/// <summary>Последний успешный ответ внешнего API. Тело хранится без изменений; разбор выполняется при чтении.</summary>
public sealed class ApiCacheRow
{
    public string CacheKey { get; set; } = string.Empty;

    public string Body { get; set; } = string.Empty;

    public DateTimeOffset FetchedAtUtc { get; set; }
}

/// <summary>Строка профиля. Всегда одна строка с id = 1.</summary>
public sealed class UserProfileRow
{
    public int Id { get; set; }

    public string DisplayName { get; set; } = string.Empty;

    public DateTimeOffset CreatedAtUtc { get; set; }

    public DateTimeOffset UpdatedAtUtc { get; set; }
}
