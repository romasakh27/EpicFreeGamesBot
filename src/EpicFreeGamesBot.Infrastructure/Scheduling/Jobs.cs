using EpicFreeGamesBot.Application.Giveaways;
using EpicFreeGamesBot.Domain.Settings;
using EpicFreeGamesBot.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Quartz;

namespace EpicFreeGamesBot.Infrastructure.Scheduling;

/// <summary>
/// Проверка Epic (DESIGN.md §7.4). Не запускается параллельно сама с собой
/// (плановый запуск и кнопка «Проверить Epic сейчас» не пересекутся).
/// </summary>
[DisallowConcurrentExecution]
internal sealed class EpicCheckJob(
    IServiceScopeFactory scopeFactory,
    DatabaseReadiness readiness,
    ILogger<EpicCheckJob> logger) : IJob
{
    public static readonly JobKey Key = new("epic-check");
    public static readonly TriggerKey TriggerKey = new("epic-check-interval");

    public async ValueTask Execute(IJobExecutionContext context, CancellationToken cancellationToken = default)
    {
        await readiness.WaitAsync(cancellationToken);
        try
        {
            await using var scope = scopeFactory.CreateAsyncScope();
            await scope.ServiceProvider.GetRequiredService<EpicCheckService>().RunAsync(cancellationToken);
        }
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
        {
            logger.LogError(ex, "Epic check job failed");
        }
    }
}

/// <summary>Раз в сутки удаляет журнал проверок Epic старше 30 дней (DESIGN.md §7.4).</summary>
[DisallowConcurrentExecution]
internal sealed class CleanupJob(
    IServiceScopeFactory scopeFactory,
    DatabaseReadiness readiness,
    TimeProvider time,
    ILogger<CleanupJob> logger) : IJob
{
    public static readonly JobKey Key = new("cleanup");
    public static readonly TriggerKey TriggerKey = new("cleanup-daily");
    public static readonly TimeSpan Retention = TimeSpan.FromDays(30);

    public async ValueTask Execute(IJobExecutionContext context, CancellationToken cancellationToken = default)
    {
        await readiness.WaitAsync(cancellationToken);
        try
        {
            await using var scope = scopeFactory.CreateAsyncScope();
            var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var threshold = time.GetUtcNow().UtcDateTime - Retention;
            var deleted = await dbContext.EpicCheckRuns
                .Where(run => run.StartedAt < threshold)
                .ExecuteDeleteAsync(cancellationToken);
            logger.LogInformation("Cleanup: {Count} old Epic check record(s) deleted", deleted);
        }
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
        {
            logger.LogError(ex, "Cleanup job failed");
        }
    }
}

/// <summary>
/// Расписание задач при старте. Интервал проверки Epic хранится в настройках БД, поэтому триггер ставится
/// после готовности БД. Дальше интервал меняет Owner из админ-панели (<see cref="QuartzEpicCheckScheduler"/>).
/// </summary>
internal sealed class JobScheduler(
    ISchedulerFactory schedulerFactory,
    IServiceScopeFactory scopeFactory,
    DatabaseReadiness readiness,
    QuartzEpicCheckScheduler epicCheckScheduler) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await readiness.WaitAsync(stoppingToken);

        TimeSpan interval;
        await using (var scope = scopeFactory.CreateAsyncScope())
        {
            interval = (await scope.ServiceProvider.GetRequiredService<IBotSettingsRepository>().GetAsync(stoppingToken))
                .EpicCheckInterval;
        }

        await epicCheckScheduler.ScheduleOnStartupAsync(interval, stoppingToken);

        var scheduler = await schedulerFactory.GetScheduler(stoppingToken);
        var cleanup = TriggerBuilder.Create()
            .WithIdentity(CleanupJob.TriggerKey)
            .ForJob(CleanupJob.Key)
            .StartAt(DateTimeOffset.UtcNow.AddHours(1))
            .WithSimpleSchedule(schedule => schedule.WithInterval(TimeSpan.FromDays(1)).RepeatForever())
            .Build();
        if (!await scheduler.Exists(CleanupJob.TriggerKey, stoppingToken))
        {
            await scheduler.ScheduleJob(cleanup, cancellationToken: stoppingToken);
        }
    }
}
