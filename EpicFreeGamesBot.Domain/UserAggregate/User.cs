using EpicFreeGamesBot.Domain.SeedWork;
using EpicFreeGamesBot.Domain.UserAggregate.ValueObjects;

namespace EpicFreeGamesBot.Domain.UserAggregate;

public class User : Entity
{
    private readonly List<UserGame> _userGames = [];

    public User() { }

    public User(
        string name, 
        TelegramInfo telegram, 
        UserRole role,
        UserStatus status, 
        string? currentCommand,
        int? currentStep,
        string? tempData,
        DateTime createdAt,
        DateTime? approvedAt,
        DateTime? deletedAt)
    {
        Name = name;
        Telegram = telegram;
        Role = role;
        Status = status;
        CurrentCommand = currentCommand;
        CurrentStep = currentStep;
        TempData = tempData;
        CreatedAt = createdAt;
        ApprovedAt = approvedAt;
        DeletedAt = deletedAt;
    }

    public string Name { get; private set; }

    public TelegramInfo Telegram { get; private set; }

    public UserRole Role { get; private set; }
    public UserStatus Status { get; private set; }

    public string? CurrentCommand { get; private set; }
    public int? CurrentStep { get; private set; }
    public string? TempData { get; private set; }

    public DateTime CreatedAt { get; private set; }
    public DateTime? ApprovedAt { get; private set; }
    public DateTime? DeletedAt { get; private set; }

    public IReadOnlyCollection<UserGame> UserGame => _userGames.AsReadOnly();
}