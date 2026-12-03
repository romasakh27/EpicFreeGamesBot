using EpicFreeGamesBot.Domain.Users;

namespace EpicFreeGamesBot.Application.MiniApp;

/// <summary>Пользователь бота, опознанный по Telegram id.</summary>
public sealed record MiniAppIdentity(Guid UserId, UserRole Role, UserStatus Status);

/// <summary>Профиль текущего пользователя для Mini App (<c>GET /api/me</c>).</summary>
public sealed record MeDto(
    Guid Id,
    string Name,
    string? Username,
    string Role,
    bool NotificationsEnabled,
    string TimeZone);

/// <summary>Игра в коллекции или игноре пользователя.</summary>
public sealed record MyGameDto(
    Guid Id,
    string Title,
    string? ImageUrl,
    string? StoreUrl,
    DateTime AddedAt,
    GameSource Source);

public enum MyGamesSort
{
    /// <summary>Сначала недавно добавленные.</summary>
    Added,

    /// <summary>По названию (А → Я).</summary>
    Title,
}

/// <summary>Одна раздача игры (UTC).</summary>
public sealed record GiveawayPeriodDto(DateTime StartsAt, DateTime EndsAt);

/// <summary>Игра в каталоге «Все раздачи»: даты раздач (новые сверху) и статус у текущего пользователя.</summary>
public sealed record CatalogGameDto(
    Guid Id,
    string Title,
    string? ImageUrl,
    string? StoreUrl,
    IReadOnlyList<GiveawayPeriodDto> Giveaways,
    bool IsActive,
    UserGameStatus? MyStatus);

public sealed record CatalogPageDto(IReadOnlyList<CatalogGameDto> Items, int Page, int PageSize, int Total);

/// <summary>
/// Чтение для Mini App проекциями, без загрузки агрегатов (DESIGN.md §6.4). Реализация — в Infrastructure.
/// </summary>
public interface IMiniAppQueries
{
    /// <summary>Кто стоит за Telegram id: для аутентификации каждого запроса, без загрузки агрегата.</summary>
    Task<MiniAppIdentity?> FindIdentityAsync(long telegramId, CancellationToken cancellationToken);

    Task<IReadOnlyList<MyGameDto>> GetMyGamesAsync(
        Guid userId,
        UserGameStatus status,
        MyGamesSort sort,
        string? search,
        string storeLocale,
        CancellationToken cancellationToken);

    /// <summary>Только игры, у которых была хотя бы одна раздача (импорт сюда не попадает, DESIGN.md §4.3).</summary>
    Task<CatalogPageDto> GetCatalogAsync(
        Guid userId,
        string? search,
        int page,
        int pageSize,
        DateTime now,
        string storeLocale,
        CancellationToken cancellationToken);
}
