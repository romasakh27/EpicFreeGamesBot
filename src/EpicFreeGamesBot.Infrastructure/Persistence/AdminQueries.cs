using EpicFreeGamesBot.Application.Admin;
using EpicFreeGamesBot.Domain.Users;
using EpicFreeGamesBot.Infrastructure.Persistence.Records;
using Microsoft.EntityFrameworkCore;

namespace EpicFreeGamesBot.Infrastructure.Persistence;

/// <summary>Чтение для админ-панели: проекции без отслеживания изменений (DESIGN.md §6.4).</summary>
internal sealed class AdminQueries(AppDbContext dbContext) : IAdminQueries
{
    /// <summary>Внешний ключ <c>user_games.user_id</c> — теневое свойство (в домене связь задаёт агрегат User).</summary>
    private const string UserIdProperty = "UserId";

    public async Task<IReadOnlyList<AdminUserDto>> GetUsersAsync(UserStatus? status, CancellationToken cancellationToken)
    {
        var users = dbContext.Users.AsNoTracking().IgnoreAutoIncludes();
        if (status is not null)
        {
            users = users.Where(user => user.Status == status);
        }

        var userGames = dbContext.Set<UserGame>().AsNoTracking();
        var rows = await users
            .OrderByDescending(user => user.CreatedAt)
            .Select(user => new
            {
                user.Id,
                user.TelegramId,
                user.Name,
                user.Username,
                user.Role,
                user.Status,
                user.NotificationsEnabled,
                user.CreatedAt,
                user.StatusChangedAt,
                CollectionCount = userGames.Count(game =>
                    EF.Property<Guid>(game, UserIdProperty) == user.Id && game.Status == UserGameStatus.Collection),
                IgnoredCount = userGames.Count(game =>
                    EF.Property<Guid>(game, UserIdProperty) == user.Id && game.Status == UserGameStatus.Ignored),
            })
            .ToListAsync(cancellationToken);

        return rows
            .Select(row => new AdminUserDto(
                row.Id,
                row.TelegramId,
                row.Name,
                row.Username,
                row.Role.Name.ToLowerInvariant(),
                row.Status.Name.ToLowerInvariant(),
                row.NotificationsEnabled,
                row.CreatedAt,
                row.StatusChangedAt,
                row.CollectionCount,
                row.IgnoredCount))
            .ToList();
    }

    public async Task<BotCountsDto> GetCountsAsync(DateTime now, CancellationToken cancellationToken)
    {
        // Пользователей единицы — считаем статусы в памяти.
        var statuses = await dbContext.Users.AsNoTracking().Select(user => user.Status).ToListAsync(cancellationToken);

        return new BotCountsDto(
            statuses.Count(status => status == UserStatus.Pending),
            statuses.Count(status => status == UserStatus.Approved),
            statuses.Count(status => status == UserStatus.Rejected),
            statuses.Count(status => status == UserStatus.Blocked),
            // Только игры, которые бот видел в раздачах Epic: личные импорты Excel в общий счётчик не входят.
            await dbContext.Games.CountAsync(
                game => dbContext.Giveaways.Any(giveaway => giveaway.GameId == game.Id), cancellationToken),
            await dbContext.Giveaways.CountAsync(cancellationToken),
            await dbContext.Giveaways.CountAsync(giveaway => giveaway.StartsAt <= now && now < giveaway.EndsAt, cancellationToken));
    }

    public async Task<EpicCheckRunDto?> GetLastCheckAsync(CancellationToken cancellationToken) =>
        await dbContext.EpicCheckRuns.AsNoTracking()
            .OrderByDescending(run => run.StartedAt)
            .ThenByDescending(run => run.Id)
            .Select(run => ToDto(run))
            .FirstOrDefaultAsync(cancellationToken);

    public async Task<IReadOnlyList<EpicCheckRunDto>> GetRecentErrorsAsync(int count, CancellationToken cancellationToken) =>
        await dbContext.EpicCheckRuns.AsNoTracking()
            .Where(run => !run.Success)
            .OrderByDescending(run => run.StartedAt)
            .ThenByDescending(run => run.Id)
            .Take(count)
            .Select(run => ToDto(run))
            .ToListAsync(cancellationToken);

    private static EpicCheckRunDto ToDto(EpicCheckRun run) =>
        new(run.StartedAt, run.FinishedAt, run.Success, run.GiveawaysFound, run.NewGiveaways, run.Error);
}
