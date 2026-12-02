using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace EpicFreeGamesBot.Infrastructure.Persistence;

/// <summary>
/// Для <c>dotnet ef migrations add</c>: контекст создаётся без запуска хоста и без секретов.
/// Подключение к БД при генерации миграций не требуется.
/// </summary>
internal sealed class DesignTimeDbContextFactory : IDesignTimeDbContextFactory<AppDbContext>
{
    public AppDbContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<AppDbContext>();
        DependencyInjection.ConfigureDbContext(options, "Host=localhost;Database=design_time");
        return new AppDbContext(options.Options);
    }
}
