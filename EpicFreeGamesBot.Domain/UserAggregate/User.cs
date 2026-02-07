using EpicFreeGamesBot.Domain.SeedWork;
using EpicFreeGamesBot.Domain.UserAggregate.ValueObjects;

namespace EpicFreeGamesBot.Domain.UserAggregate;

public class User : Entity
{
    private readonly List<UserGame> _userGames = [];

    public User() { }

    private User(
        string name, 
        TelegramInfo telegram, 
        UserRole role,
        UserStatus status, 
        DialogState state)
    {
        Name = name;
        Telegram = telegram;
        Role = role;
        Status = status;
        State = state;
        CreatedAt = DateTime.UtcNow;
    }

    public string Name { get; private set; }

    public TelegramInfo Telegram { get; private set; }

    public UserRole Role { get; private set; }
    public UserStatus Status { get; private set; }

    public DialogState State { get; private set; }

    public DateTime CreatedAt { get; private set; }
    public DateTime? ApprovedAt { get; private set; }
    public DateTime? DeletedAt { get; private set; }

    public IReadOnlyCollection<UserGame> UserGame => _userGames.AsReadOnly();

    /*public static User Register(
        string name,
        long chatId,
        string? userName)
    {
        if (string.IsNullOrEmpty(name))
            throw new ArgumentException($"'{nameof(name)}' cannot be null or empty.", nameof(name));
        
        var telegram = TelegramInfo.Create(chatId, userName);
        var role = UserRole.User;
        
        return new User()
    }*/
}