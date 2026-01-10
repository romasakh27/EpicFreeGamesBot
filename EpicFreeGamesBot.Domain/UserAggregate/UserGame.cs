using EpicFreeGamesBot.Domain.SeedWork;

namespace EpicFreeGamesBot.Domain.UserAggregate;

public class UserGame : Entity
{
    public UserGame() { }

    private UserGame(
        Guid userId,
        Guid gameId,
        int orderNumber)
    {
        UserId = userId;
        GameId = gameId;
        OrderNumber = orderNumber;
        CreatedAt = DateTime.UtcNow;
    }

    public Guid UserId { get; private set; }
    public User User { get; private set; }

    public Guid GameId { get; private set; }
    public Game Game { get; private set; }

    public int OrderNumber { get; private set; }
    public DateTime CreatedAt { get; private set; }
}