using EpicFreeGamesBot.Domain.Games;
using EpicFreeGamesBot.Domain.Giveaways;
using EpicFreeGamesBot.Domain.Settings;
using EpicFreeGamesBot.Domain.Users;
using EpicFreeGamesBot.Infrastructure.Persistence.Records;
using Microsoft.EntityFrameworkCore;

namespace EpicFreeGamesBot.Infrastructure.Persistence;

/// <summary>
/// Контекст БД. Конфигурации — <c>IEntityTypeConfiguration&lt;T&gt;</c> в <c>Persistence/Configurations</c>;
/// имена таблиц и колонок в snake_case (удобно для ручного SQL, DESIGN.md §3.4).
/// </summary>
public sealed class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)
{
    public DbSet<User> Users => Set<User>();

    public DbSet<Game> Games => Set<Game>();

    public DbSet<Giveaway> Giveaways => Set<Giveaway>();

    public DbSet<BotSettings> BotSettings => Set<BotSettings>();

    public DbSet<GiveawayDelivery> GiveawayDeliveries => Set<GiveawayDelivery>();

    public DbSet<EpicCheckRun> EpicCheckRuns => Set<EpicCheckRun>();

    protected override void OnModelCreating(ModelBuilder modelBuilder) =>
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(AppDbContext).Assembly);

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        // Все даты в домене — UTC; PostgreSQL хранит их как timestamp with time zone.
        configurationBuilder.Properties<DateTime>().HaveColumnType("timestamp with time zone");
    }
}
