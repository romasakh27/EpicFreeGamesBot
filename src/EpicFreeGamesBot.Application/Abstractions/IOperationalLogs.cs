namespace EpicFreeGamesBot.Application.Abstractions;

/// <summary>
/// Журнал доставок раздач: гарантирует «каждому пользователю ровно один раз» (DESIGN.md §5.4).
/// Записи сохраняются вместе с остальными изменениями через <c>IUnitOfWork</c>.
/// </summary>
public interface IGiveawayDeliveryLog
{
    Task<bool> ExistsAsync(Guid giveawayId, Guid userId, CancellationToken cancellationToken);

    void Add(Guid giveawayId, Guid userId, int chatMessageId, DateTime sentAt);
}

/// <summary>Результат одной проверки Epic.</summary>
public sealed record EpicCheckRunRecord(
    DateTime StartedAt,
    DateTime FinishedAt,
    bool Success,
    int GiveawaysFound,
    int NewGiveaways,
    string? Error);

/// <summary>Журнал проверок Epic: статус бота и алерты о сбоях (DESIGN.md §5.1).</summary>
public interface IEpicCheckLog
{
    /// <summary>Сколько последних проверок подряд завершились ошибкой.</summary>
    Task<int> GetConsecutiveFailuresAsync(CancellationToken cancellationToken);

    void Add(EpicCheckRunRecord run);
}
