namespace EpicFreeGamesBot.Domain.Users;

public interface IUserRepository
{
    Task<User?> GetByIdAsync(Guid id, CancellationToken cancellationToken);

    Task<User?> GetByTelegramIdAsync(long telegramId, CancellationToken cancellationToken);

    Task<bool> OwnerExistsAsync(CancellationToken cancellationToken);

    /// <summary>Одобренные Admin и Owner.</summary>
    Task<IReadOnlyList<User>> GetAdminsAsync(CancellationToken cancellationToken);

    /// <summary>Одобренные пользователи с включёнными уведомлениями — получатели рассылки.</summary>
    Task<IReadOnlyList<User>> GetNotificationRecipientsAsync(CancellationToken cancellationToken);

    void Add(User user);
}
