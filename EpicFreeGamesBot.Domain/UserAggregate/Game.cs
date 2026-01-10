using EpicFreeGamesBot.Domain.SeedWork;

namespace EpicFreeGamesBot.Domain.UserAggregate;

public class Game : Entity
{
    public Game() { }

    private Game(
        string title,
        string? imageUrl,
        string? pageSlug)
    {
        Title = title;
        ImageUrl = imageUrl;
        PageSlug = pageSlug;
        CreatedAt = DateTime.UtcNow;
    }

    public string Title { get; private set; }
    public string? ImageUrl { get; private set; }
    public string? PageSlug { get; private set; }
    public DateTime CreatedAt { get; private set; }
}