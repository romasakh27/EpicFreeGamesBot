using EpicFreeGamesBot.Application.Abstractions;
using Microsoft.Extensions.Logging;
using Quartz;

namespace EpicFreeGamesBot.Infrastructure.Scheduling;

/// <summary>
/// Расписание проверки Epic на Quartz (DESIGN.md §7.4): триггер с интервалом из настроек,
/// перепланировка без перезапуска и внеплановый запуск («Проверить Epic сейчас»).
/// </summary>
internal sealed class QuartzEpicCheckScheduler(
    ISchedulerFactory schedulerFactory,
    TimeProvider time,
    ILogger<QuartzEpicCheckScheduler> logger) : IEpicCheckScheduler
{
    public bool IsEnabled => true;

    public async Task<DateTime?> GetNextCheckAsync(CancellationToken cancellationToken)
    {
        var scheduler = await schedulerFactory.GetScheduler(cancellationToken);
        var trigger = await scheduler.GetTrigger(EpicCheckJob.TriggerKey, cancellationToken);
        return trigger?.NextFireTimeUtc?.UtcDateTime;
    }

    public async Task<bool> IsCheckRunningAsync(CancellationToken cancellationToken)
    {
        var scheduler = await schedulerFactory.GetScheduler(cancellationToken);
        var running = await scheduler.QueryFireInstances(new FireInstanceQuery { Job = EpicCheckJob.Key }, cancellationToken);
        return running.Items.Count > 0;
    }

    public async Task<bool> TriggerNowAsync(CancellationToken cancellationToken)
    {
        // Задача помечена [DisallowConcurrentExecution]: если проверка уже идёт, эта подождёт её окончания.
        var scheduler = await schedulerFactory.GetScheduler(cancellationToken);
        await scheduler.TriggerJob(EpicCheckJob.Key, cancellationToken);
        logger.LogInformation("Epic check triggered manually");
        return true;
    }

    /// <summary>Первая постановка при старте приложения: проверка сразу, дальше — с интервалом.</summary>
    public Task ScheduleOnStartupAsync(TimeSpan interval, CancellationToken cancellationToken) =>
        SetTriggerAsync(interval, time.GetUtcNow(), cancellationToken);

    public async Task RescheduleAsync(TimeSpan interval, CancellationToken cancellationToken)
    {
        var scheduler = await schedulerFactory.GetScheduler(cancellationToken);
        var current = await scheduler.GetTrigger(EpicCheckJob.TriggerKey, cancellationToken);
        await SetTriggerAsync(interval, NextStart(current?.PreviousFireTimeUtc, interval, time.GetUtcNow()), cancellationToken);
    }

    /// <summary>
    /// Отсчёт нового интервала — от прошлой плановой проверки; если этот момент уже прошёл
    /// (или проверок ещё не было), проверяем сразу.
    /// </summary>
    internal static DateTimeOffset NextStart(DateTimeOffset? previous, TimeSpan interval, DateTimeOffset now) =>
        previous is { } last && last + interval > now ? last + interval : now;

    private async Task SetTriggerAsync(TimeSpan interval, DateTimeOffset startAt, CancellationToken cancellationToken)
    {
        var scheduler = await schedulerFactory.GetScheduler(cancellationToken);
        var trigger = TriggerBuilder.Create()
            .WithIdentity(EpicCheckJob.TriggerKey)
            .ForJob(EpicCheckJob.Key)
            .StartAt(startAt)
            .WithSimpleSchedule(schedule => schedule
                .WithInterval(interval)
                .RepeatForever())
            .Build();

        if (await scheduler.Exists(EpicCheckJob.TriggerKey, cancellationToken))
        {
            await scheduler.RescheduleJob(EpicCheckJob.TriggerKey, trigger, cancellationToken);
        }
        else
        {
            await scheduler.ScheduleJob(trigger, cancellationToken: cancellationToken);
        }

        logger.LogInformation("Epic check scheduled every {Interval}, next at {NextCheck:u}", interval, startAt);
    }
}

/// <summary>Планировщик выключен (<c>Scheduler:Enabled=false</c>, интеграционные тесты): проверок по расписанию нет.</summary>
internal sealed class DisabledEpicCheckScheduler : IEpicCheckScheduler
{
    public bool IsEnabled => false;

    public Task<DateTime?> GetNextCheckAsync(CancellationToken cancellationToken) => Task.FromResult<DateTime?>(null);

    public Task<bool> IsCheckRunningAsync(CancellationToken cancellationToken) => Task.FromResult(false);

    public Task<bool> TriggerNowAsync(CancellationToken cancellationToken) => Task.FromResult(false);

    public Task RescheduleAsync(TimeSpan interval, CancellationToken cancellationToken) => Task.CompletedTask;
}
