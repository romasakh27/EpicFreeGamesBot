using Microsoft.EntityFrameworkCore;

namespace EpicFreeGamesBot.Infrastructure.Persistence;

/// <summary>
/// Контекст БД. Сущности и миграции добавляются на этапе 1; конфигурации —
/// через <c>IEntityTypeConfiguration&lt;T&gt;</c> в этой сборке (DESIGN.md §6.4).
/// </summary>
public sealed class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)
{
    protected override void OnModelCreating(ModelBuilder modelBuilder) =>
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(AppDbContext).Assembly);
}
