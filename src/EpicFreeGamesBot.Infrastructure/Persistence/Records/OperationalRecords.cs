namespace EpicFreeGamesBot.Infrastructure.Persistence.Records;

/// <summary>
/// Факт доставки раздачи пользователю (DESIGN.md §6.1). Технический журнал, не доменный агрегат:
/// уникальность (GiveawayId, UserId) не даёт отправить одну раздачу дважды.
/// </summary>
public sealed class GiveawayDelivery
{
    public long Id { get; set; }

    public Guid GiveawayId { get; set; }

    public Guid UserId { get; set; }

    public int ChatMessageId { get; set; }

    public DateTime SentAt { get; set; }
}

/// <summary>Одна проверка Epic: для статуса бота и алертов (DESIGN.md §5.1). Хранится 30 дней.</summary>
public sealed class EpicCheckRun
{
    public const int MaxErrorLength = 2000;

    public long Id { get; set; }

    public DateTime StartedAt { get; set; }

    public DateTime FinishedAt { get; set; }

    public bool Success { get; set; }

    public int GiveawaysFound { get; set; }

    public int NewGiveaways { get; set; }

    public string? Error { get; set; }
}
