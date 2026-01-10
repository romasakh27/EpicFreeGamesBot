namespace EpicFreeGamesBot.Domain.UserAggregate;

public class User
{
    private readonly List<UserGame> _userGames = [];

    public User() { }

    
    
    public Guid Id { get; private set; }
    public string Name { get; private set; }

    // public TelegramInfo Telegram { get; private set; }

    // public UserRole Role { get; private set; }
    // public UserStatus Status { get; private set; }

    public string? CurrentCommand { get; private set; }
    public int? CurrentStep { get; private set; }
    public string? TempData { get; private set; }

    public DateTime CreatedAt { get; private set; }
    public DateTime? ApprovedAt { get; private set; }
    public DateTime? DeletedAt { get; private set; }

    public IReadOnlyCollection<UserGame> UserGame => _userGames.AsReadOnly();
}