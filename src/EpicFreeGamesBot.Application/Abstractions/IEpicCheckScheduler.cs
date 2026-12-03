namespace EpicFreeGamesBot.Application.Abstractions;

/// <summary>Расписание проверки Epic (DESIGN.md §7.4): реализация — Quartz в Infrastructure.</summary>
public interface IEpicCheckScheduler
{
    /// <summary><c>false</c>, если фоновые задачи выключены (<c>Scheduler:Enabled=false</c>).</summary>
    bool IsEnabled { get; }

    /// <summary>Время следующей плановой проверки (UTC) или <c>null</c>, если её нет.</summary>
    Task<DateTime?> GetNextCheckAsync(CancellationToken cancellationToken);

    /// <summary>Идёт ли проверка прямо сейчас.</summary>
    Task<bool> IsCheckRunningAsync(CancellationToken cancellationToken);

    /// <summary>«Проверить Epic сейчас»: внеплановый запуск. Параллельно с идущей проверкой не выполнится.</summary>
    /// <returns><c>false</c>, если планировщик выключен.</returns>
    Task<bool> TriggerNowAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Новый интервал без перезапуска: следующая проверка — через <paramref name="interval"/> после предыдущей
    /// (или сразу, если этот момент уже прошёл), дальше — с новым интервалом.
    /// </summary>
    Task RescheduleAsync(TimeSpan interval, CancellationToken cancellationToken);
}
