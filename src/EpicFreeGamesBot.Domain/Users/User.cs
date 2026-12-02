using EpicFreeGamesBot.Domain.SeedWork;

namespace EpicFreeGamesBot.Domain.Users;

/// <summary>
/// Пользователь бота (корень агрегата). Владеет своим списком игр со статусами.
/// Правило «Owner ровно один» затрагивает несколько агрегатов, поэтому проверяется
/// в сценарии и уникальным индексом в БД, а не здесь.
/// </summary>
public sealed class User : Entity, IAggregateRoot
{
    public const int MaxNameLength = 256;

    private readonly List<UserGame> _games = [];

    private User() { }

    public long TelegramId { get; private set; }

    public string Name { get; private set; } = null!;

    public string? Username { get; private set; }

    public UserRole Role { get; private set; } = null!;

    public UserStatus Status { get; private set; } = null!;

    public bool NotificationsEnabled { get; private set; }

    public DateTime CreatedAt { get; private set; }

    public DateTime StatusChangedAt { get; private set; }

    public IReadOnlyCollection<UserGame> Games => _games.AsReadOnly();

    public bool IsApproved => Status == UserStatus.Approved;

    public bool IsAdmin => IsApproved && (Role == UserRole.Admin || Role == UserRole.Owner);

    public bool IsOwner => Role == UserRole.Owner;

    /// <summary>Новая заявка: статус Pending, роль User, уведомления включены.</summary>
    public static User Register(long telegramId, string name, string? username, DateTime now)
    {
        if (telegramId <= 0)
        {
            throw new DomainException("Telegram id must be positive.");
        }

        var user = new User
        {
            TelegramId = telegramId,
            Name = NormalizeName(name, telegramId),
            Username = NormalizeUsername(username),
            Role = UserRole.User,
            Status = UserStatus.Pending,
            NotificationsEnabled = true,
            CreatedAt = now,
            StatusChangedAt = now,
        };

        user.AddDomainEvent(new UserRegistered(user.Id));
        return user;
    }

    /// <summary>Имя и @username обновляются при каждом апдейте от пользователя.</summary>
    public void UpdateProfile(string name, string? username)
    {
        Name = NormalizeName(name, TelegramId);
        Username = NormalizeUsername(username);
    }

    /// <returns><c>false</c>, если заявка уже обработана (статус не Pending).</returns>
    public bool Approve(DateTime now)
    {
        if (Status != UserStatus.Pending)
        {
            return false;
        }

        SetStatus(UserStatus.Approved, now);
        AddDomainEvent(new UserApproved(Id));
        return true;
    }

    /// <returns><c>false</c>, если заявка уже обработана (статус не Pending).</returns>
    public bool Reject(DateTime now)
    {
        if (Status != UserStatus.Pending)
        {
            return false;
        }

        SetStatus(UserStatus.Rejected, now);
        AddDomainEvent(new UserRejected(Id));
        return true;
    }

    /// <summary>
    /// Холодный старт (DESIGN.md §3.4): пользователь становится Owner и получает доступ.
    /// Событие одобрения не публикуется — сценарий /claim сам отвечает пользователю.
    /// </summary>
    public void BecomeOwner(DateTime now)
    {
        Role = UserRole.Owner;
        if (Status != UserStatus.Approved)
        {
            SetStatus(UserStatus.Approved, now);
        }

        NotificationsEnabled = true;
    }

    public void EnableNotifications() => NotificationsEnabled = true;

    /// <summary>Например, когда пользователь заблокировал бота (DESIGN.md §4.6).</summary>
    public void DisableNotifications() => NotificationsEnabled = false;

    public UserGameStatus? GetGameStatus(Guid gameId) =>
        _games.FirstOrDefault(game => game.GameId == gameId)?.Status;

    /// <summary>Добавить игру в коллекцию или игнор, либо перенести между ними.</summary>
    public void SetGameStatus(Guid gameId, UserGameStatus status, GameSource source, DateTime now)
    {
        EnsureApproved();

        var existing = _games.FirstOrDefault(game => game.GameId == gameId);
        if (existing is null)
        {
            _games.Add(new UserGame(gameId, status, source, now));
        }
        else
        {
            existing.ChangeStatus(status);
        }
    }

    /// <returns><c>false</c>, если у игры не было статуса.</returns>
    public bool ClearGameStatus(Guid gameId)
    {
        EnsureApproved();
        return _games.RemoveAll(game => game.GameId == gameId) > 0;
    }

    private void SetStatus(UserStatus status, DateTime now)
    {
        Status = status;
        StatusChangedAt = now;
    }

    private void EnsureApproved()
    {
        if (!IsApproved)
        {
            throw new DomainException("Only approved users can manage games.");
        }
    }

    private static string NormalizeName(string name, long telegramId)
    {
        var trimmed = name.Trim();
        if (trimmed.Length == 0)
        {
            return $"id{telegramId}";
        }

        return trimmed.Length <= MaxNameLength ? trimmed : trimmed[..MaxNameLength];
    }

    private static string? NormalizeUsername(string? username) =>
        string.IsNullOrWhiteSpace(username) ? null : username.Trim().TrimStart('@');
}
