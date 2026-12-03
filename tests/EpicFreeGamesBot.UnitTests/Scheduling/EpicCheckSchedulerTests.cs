using EpicFreeGamesBot.Infrastructure.Scheduling;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Quartz;

namespace EpicFreeGamesBot.UnitTests.Scheduling;

/// <summary>Перепланировка проверки Epic без перезапуска (DESIGN.md §7.4, критерий этапа 3).</summary>
public class EpicCheckSchedulerTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 3, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Next_start_counts_new_interval_from_previous_check()
    {
        // Последняя проверка час назад: интервал 3 ч → через 2 ч; интервал 30 мин → момент прошёл, сразу.
        Assert.Equal(Now.AddHours(2), QuartzEpicCheckScheduler.NextStart(Now.AddHours(-1), TimeSpan.FromHours(3), Now));
        Assert.Equal(Now, QuartzEpicCheckScheduler.NextStart(Now.AddHours(-1), TimeSpan.FromMinutes(30), Now));
        Assert.Equal(Now, QuartzEpicCheckScheduler.NextStart(null, TimeSpan.FromHours(3), Now));
    }

    [Fact]
    public async Task Reschedule_replaces_the_trigger_interval()
    {
        var ct = TestContext.Current.CancellationToken;
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddQuartz(quartz => quartz.AddJob<EpicCheckJob>(job => job.WithIdentity(EpicCheckJob.Key).StoreDurably()));
        await using var provider = services.BuildServiceProvider();

        var factory = provider.GetRequiredService<ISchedulerFactory>();
        var scheduler = new QuartzEpicCheckScheduler(
            factory, TimeProvider.System, NullLogger<QuartzEpicCheckScheduler>.Instance);

        await scheduler.ScheduleOnStartupAsync(TimeSpan.FromHours(3), ct);
        Assert.Equal(TimeSpan.FromHours(3), await IntervalAsync(factory, ct));
        Assert.NotNull(await scheduler.GetNextCheckAsync(ct));

        await scheduler.RescheduleAsync(TimeSpan.FromMinutes(30), ct);
        Assert.Equal(TimeSpan.FromMinutes(30), await IntervalAsync(factory, ct));
        Assert.False(await scheduler.IsCheckRunningAsync(ct));

        static async Task<TimeSpan> IntervalAsync(ISchedulerFactory factory, CancellationToken ct)
        {
            var quartz = await factory.GetScheduler(ct);
            var trigger = Assert.IsAssignableFrom<ISimpleTrigger>(await quartz.GetTrigger(EpicCheckJob.TriggerKey, ct));
            return trigger.RepeatInterval;
        }
    }
}
