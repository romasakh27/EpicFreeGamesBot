using EpicFreeGamesBot.Domain.Users;

namespace EpicFreeGamesBot.Application.Admin;

/// <summary>Пользователь в админ-панели (DESIGN.md §4.4). Роль и статус — строками в нижнем регистре.</summary>
public sealed record AdminUserDto(
    Guid Id,
    long TelegramId,
    string Name,
    string? Username,
    string Role,
    string Status,
    bool NotificationsEnabled,
    DateTime CreatedAt,
    DateTime StatusChangedAt,
    int CollectionCount,
    int IgnoredCount);

/// <summary>Одна проверка Epic из журнала.</summary>
public sealed record EpicCheckRunDto(
    DateTime StartedAt,
    DateTime FinishedAt,
    bool Success,
    int GiveawaysFound,
    int NewGiveaways,
    string? Error);

/// <summary>Счётчики для статуса бота.</summary>
public sealed record BotCountsDto(
    int PendingUsers,
    int ApprovedUsers,
    int RejectedUsers,
    int BlockedUsers,
    /// <summary>Игры, которые хоть раз раздавались (каталог «Все раздачи»); импортированные из Excel не считаются.</summary>
    int Games,
    int Giveaways,
    int ActiveGiveaways);

/// <summary>«Статус бота» (DESIGN.md §4.4).</summary>
public sealed record BotStatusDto(
    string Version,
    DateTime StartedAt,
    bool SchedulerEnabled,
    bool CheckRunning,
    int EpicCheckIntervalMinutes,
    DateTime? NextCheckAt,
    EpicCheckRunDto? LastCheck,
    IReadOnlyList<EpicCheckRunDto> RecentErrors,
    BotCountsDto Counts);

/// <summary>Настройки бота для админ-панели (DESIGN.md §8.2). Интервал — в минутах.</summary>
public sealed record SettingsDto(
    int EpicCheckIntervalMinutes,
    string EpicCountry,
    string EpicLocale,
    string TimeZoneId,
    bool RegistrationOpen,
    bool MaintenanceMode,
    DateTime UpdatedAt);

/// <summary>Чтение для админ-панели: проекции без загрузки агрегатов (DESIGN.md §6.4).</summary>
public interface IAdminQueries
{
    /// <summary>Пользователи, новые заявки сверху. <paramref name="status"/> = <c>null</c> — все.</summary>
    Task<IReadOnlyList<AdminUserDto>> GetUsersAsync(UserStatus? status, CancellationToken cancellationToken);

    Task<BotCountsDto> GetCountsAsync(DateTime now, CancellationToken cancellationToken);

    Task<EpicCheckRunDto?> GetLastCheckAsync(CancellationToken cancellationToken);

    /// <summary>Последние неудачные проверки, новые сверху.</summary>
    Task<IReadOnlyList<EpicCheckRunDto>> GetRecentErrorsAsync(int count, CancellationToken cancellationToken);
}
