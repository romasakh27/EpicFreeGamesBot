namespace EpicFreeGamesBot.API.Models;

public class GameDTO
{
    public string? Title { get; init; }
    public string? TallImageUrl { get; init; }
    public string? PageSlug { get; init; }
    public decimal DiscountPrice { get; init; }
    public DateTime? StartDate { get; init; }
    public DateTime? EndDate { get; init; }
}