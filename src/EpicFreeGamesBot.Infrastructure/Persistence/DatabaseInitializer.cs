using EpicFreeGamesBot.Application.Owner;
using EpicFreeGamesBot.Domain.Settings;
using EpicFreeGamesBot.Domain.Users;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace EpicFreeGamesBot.Infrastructure.Persistence;

/// <summary>
/// Сигнал «БД готова»: миграции применены, настройки созданы. Бот и фоновые задачи ждут его,
/// а процесс при недоступной БД не падает, а повторяет попытки (<c>/health/ready</c> покажет 503).
/// </summary>
public sealed class DatabaseReadiness
{
    private readonly TaskCompletionSource _ready = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public bool IsReady => _ready.Task.IsCompletedSuccessfully;

    public Task WaitAsync(CancellationToken cancellationToken) => _ready.Task.WaitAsync(cancellationToken);

    internal void MarkReady() => _ready.TrySetResult();
}

/// <summary>
/// Старт (DESIGN.md §9, §3.4, §8.2): применить миграции, создать настройки по умолчанию,
/// при отсутствии Owner выдать одноразовый код /claim и записать его в лог.
/// </summary>
internal sealed class DatabaseInitializer(
    IServiceScopeFactory scopeFactory,
    DatabaseReadiness readiness,
    OwnerClaimCodeStore claimCodes,
    TimeProvider time,
    ILogger<DatabaseInitializer> logger) : BackgroundService
{
    private static readonly TimeSpan RetryDelay = TimeSpan.FromSeconds(5);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await InitializeAsync(stoppingToken);
                readiness.MarkReady();
                return;
            }
            catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
            {
                logger.LogWarning(ex, "Database initialization failed, retrying in {Delay}", RetryDelay);
                await Task.Delay(RetryDelay, time, stoppingToken);
            }
        }
    }

    private async Task InitializeAsync(CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        await dbContext.Database.MigrateAsync(cancellationToken);

        var settings = scope.ServiceProvider.GetRequiredService<IBotSettingsRepository>();
        if (!await settings.ExistsAsync(cancellationToken))
        {
            settings.Add(BotSettings.CreateDefault(time.GetUtcNow().UtcDateTime));
            await dbContext.SaveChangesAsync(cancellationToken);
            logger.LogInformation("Default bot settings created");
        }

        var users = scope.ServiceProvider.GetRequiredService<IUserRepository>();
        if (!await users.OwnerExistsAsync(cancellationToken))
        {
            var code = claimCodes.Generate();
            logger.LogWarning("Bot owner is not set. Send this command to the bot to become the owner: /claim {Code}", code);
        }

        logger.LogInformation("Database is ready");
    }
}
