namespace EpicFreeGamesBot.Domain.Games;

public interface IGameRepository
{
    Task<Game?> GetByIdAsync(Guid id, CancellationToken cancellationToken);

    Task<Game?> FindByEpicIdAsync(string epicNamespace, string epicId, CancellationToken cancellationToken);

    Task<Game?> FindByNormalizedTitleAsync(string normalizedTitle, CancellationToken cancellationToken);

    void Add(Game game);
}
