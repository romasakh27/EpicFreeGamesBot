using EpicFreeGamesBot.Domain.SeedWork;

namespace EpicFreeGamesBot.Domain.Users;

/// <summary>Статус игры у пользователя. «Без статуса» — это отсутствие записи (DESIGN.md §6.2).</summary>
public enum UserGameStatus
{
    Collection = 1,
    Ignored = 2,
}

/// <summary>Откуда игра попала в список пользователя.</summary>
public enum GameSource
{
    Giveaway = 1,
    Import = 2,
    Catalog = 3,
}

/// <summary>
/// Связь «пользователь — игра» со статусом. Сущность внутри агрегата <see cref="User"/>:
/// меняется только через его методы.
/// </summary>
public sealed class UserGame : Entity
{
    private UserGame() { }

    internal UserGame(Guid gameId, UserGameStatus status, GameSource source, DateTime addedAt)
    {
        GameId = gameId;
        Status = status;
        Source = source;
        AddedAt = addedAt;
    }

    public Guid GameId { get; private set; }

    public UserGameStatus Status { get; private set; }

    public GameSource Source { get; private set; }

    public DateTime AddedAt { get; private set; }

    internal void ChangeStatus(UserGameStatus status) => Status = status;
}
