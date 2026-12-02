namespace EpicFreeGamesBot.Domain.Giveaways;

public interface IGiveawayRepository
{
    Task<bool> AnyAsync(CancellationToken cancellationToken);

    Task<Giveaway?> FindAsync(Guid gameId, DateTime startsAt, CancellationToken cancellationToken);

    /// <summary>Раздачи, активные в момент <paramref name="moment"/>, по возрастанию окончания.</summary>
    Task<IReadOnlyList<Giveaway>> GetActiveAsync(DateTime moment, CancellationToken cancellationToken);

    void Add(Giveaway giveaway);
}
