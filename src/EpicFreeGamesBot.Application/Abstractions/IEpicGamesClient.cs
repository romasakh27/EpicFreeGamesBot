using EpicFreeGamesBot.Domain.Games;

namespace EpicFreeGamesBot.Application.Abstractions;

/// <summary>Текущая раздача в Epic: игра и интервал бесплатности (UTC).</summary>
public sealed record EpicGiveawayOffer(EpicGameData Game, DateTime StartsAt, DateTime EndsAt);

/// <summary>Источник раздач. Реализация — HTTP-клиент Epic (Infrastructure).</summary>
public interface IEpicGamesClient
{
    /// <summary>Игры, которые бесплатны прямо сейчас (активная акция со 100% скидкой).</summary>
    Task<IReadOnlyList<EpicGiveawayOffer>> GetCurrentGiveawaysAsync(
        string country,
        string locale,
        CancellationToken cancellationToken);
}
