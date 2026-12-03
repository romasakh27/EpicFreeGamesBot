namespace EpicFreeGamesBot.Domain.Games;

public interface IGameRepository
{
    Task<Game?> GetByIdAsync(Guid id, CancellationToken cancellationToken);

    Task<Game?> FindByEpicIdAsync(string epicNamespace, string epicId, CancellationToken cancellationToken);

    Task<Game?> FindByNormalizedTitleAsync(string normalizedTitle, CancellationToken cancellationToken);

    /// <summary>Весь справочник — для импорта Excel: сопоставление тысяч строк в памяти, а не запросом на строку.</summary>
    Task<IReadOnlyList<Game>> GetAllAsync(CancellationToken cancellationToken);

    void Add(Game game);
}
