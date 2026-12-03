using EpicFreeGamesBot.Application.Abstractions;
using EpicFreeGamesBot.Domain.Games;
using EpicFreeGamesBot.Domain.Giveaways;
using EpicFreeGamesBot.Domain.Settings;
using EpicFreeGamesBot.Domain.Users;
using EpicFreeGamesBot.Infrastructure.Persistence.Records;
using Microsoft.EntityFrameworkCore;

namespace EpicFreeGamesBot.Infrastructure.Persistence;

internal sealed class UserRepository(AppDbContext dbContext) : IUserRepository
{
    // Игры пользователя подгружаются автоматически (AutoInclude в конфигурации).

    public Task<User?> GetByIdAsync(Guid id, CancellationToken cancellationToken) =>
        dbContext.Users.FirstOrDefaultAsync(user => user.Id == id, cancellationToken);

    public Task<User?> GetByTelegramIdAsync(long telegramId, CancellationToken cancellationToken) =>
        dbContext.Users.FirstOrDefaultAsync(user => user.TelegramId == telegramId, cancellationToken);

    public Task<bool> OwnerExistsAsync(CancellationToken cancellationToken) =>
        dbContext.Users.AnyAsync(user => user.Role == UserRole.Owner, cancellationToken);

    public async Task<IReadOnlyList<User>> GetAdminsAsync(CancellationToken cancellationToken) =>
        await dbContext.Users
            .Where(user => user.Status == UserStatus.Approved
                && (user.Role == UserRole.Admin || user.Role == UserRole.Owner))
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<User>> GetNotificationRecipientsAsync(CancellationToken cancellationToken) =>
        await dbContext.Users
            .Where(user => user.Status == UserStatus.Approved && user.NotificationsEnabled)
            .ToListAsync(cancellationToken);

    public void Add(User user) => dbContext.Users.Add(user);
}

internal sealed class GameRepository(AppDbContext dbContext) : IGameRepository
{
    public async Task<Game?> GetByIdAsync(Guid id, CancellationToken cancellationToken) =>
        await dbContext.Games.FindAsync([id], cancellationToken);

    public async Task<Game?> FindByEpicIdAsync(string epicNamespace, string epicId, CancellationToken cancellationToken) =>
        dbContext.Games.Local.FirstOrDefault(game => game.EpicNamespace == epicNamespace && game.EpicId == epicId)
        ?? await dbContext.Games.FirstOrDefaultAsync(
            game => game.EpicNamespace == epicNamespace && game.EpicId == epicId, cancellationToken);

    public async Task<Game?> FindByNormalizedTitleAsync(string normalizedTitle, CancellationToken cancellationToken) =>
        dbContext.Games.Local.FirstOrDefault(game => game.NormalizedTitle == normalizedTitle)
        ?? await dbContext.Games
            .OrderBy(game => game.CreatedAt)
            .FirstOrDefaultAsync(game => game.NormalizedTitle == normalizedTitle, cancellationToken);

    public async Task<IReadOnlyList<Game>> GetAllAsync(CancellationToken cancellationToken) =>
        await dbContext.Games.OrderBy(game => game.CreatedAt).ToListAsync(cancellationToken);

    public void Add(Game game) => dbContext.Games.Add(game);
}

internal sealed class GiveawayRepository(AppDbContext dbContext) : IGiveawayRepository
{
    public Task<bool> AnyAsync(CancellationToken cancellationToken) =>
        dbContext.Giveaways.AnyAsync(cancellationToken);

    public async Task<Giveaway?> FindAsync(Guid gameId, DateTime startsAt, CancellationToken cancellationToken) =>
        dbContext.Giveaways.Local.FirstOrDefault(giveaway => giveaway.GameId == gameId && giveaway.StartsAt == startsAt)
        ?? await dbContext.Giveaways.FirstOrDefaultAsync(
            giveaway => giveaway.GameId == gameId && giveaway.StartsAt == startsAt, cancellationToken);

    public async Task<IReadOnlyList<Giveaway>> GetActiveAsync(DateTime moment, CancellationToken cancellationToken) =>
        await dbContext.Giveaways
            .Where(giveaway => giveaway.StartsAt <= moment && moment < giveaway.EndsAt)
            .OrderBy(giveaway => giveaway.EndsAt)
            .ToListAsync(cancellationToken);

    public void Add(Giveaway giveaway) => dbContext.Giveaways.Add(giveaway);
}

internal sealed class BotSettingsRepository(AppDbContext dbContext) : IBotSettingsRepository
{
    public async Task<BotSettings> GetAsync(CancellationToken cancellationToken) =>
        await dbContext.BotSettings.FindAsync([BotSettings.SingletonId], cancellationToken)
        ?? throw new InvalidOperationException("Bot settings are not initialized.");

    public Task<bool> ExistsAsync(CancellationToken cancellationToken) =>
        dbContext.BotSettings.AnyAsync(settings => settings.Id == BotSettings.SingletonId, cancellationToken);

    public void Add(BotSettings settings) => dbContext.BotSettings.Add(settings);
}

internal sealed class GiveawayDeliveryLog(AppDbContext dbContext) : IGiveawayDeliveryLog
{
    public async Task<bool> ExistsAsync(Guid giveawayId, Guid userId, CancellationToken cancellationToken) =>
        dbContext.GiveawayDeliveries.Local.Any(delivery => delivery.GiveawayId == giveawayId && delivery.UserId == userId)
        || await dbContext.GiveawayDeliveries.AnyAsync(
            delivery => delivery.GiveawayId == giveawayId && delivery.UserId == userId, cancellationToken);

    public void Add(Guid giveawayId, Guid userId, int chatMessageId, DateTime sentAt) =>
        dbContext.GiveawayDeliveries.Add(new GiveawayDelivery
        {
            GiveawayId = giveawayId,
            UserId = userId,
            ChatMessageId = chatMessageId,
            SentAt = sentAt,
        });
}

internal sealed class EpicCheckLog(AppDbContext dbContext) : IEpicCheckLog
{
    public async Task<int> GetConsecutiveFailuresAsync(CancellationToken cancellationToken)
    {
        var lastSuccess = await dbContext.EpicCheckRuns
            .Where(run => run.Success)
            .MaxAsync(run => (DateTime?)run.StartedAt, cancellationToken);

        return await dbContext.EpicCheckRuns
            .CountAsync(run => !run.Success && (lastSuccess == null || run.StartedAt > lastSuccess), cancellationToken);
    }

    public void Add(EpicCheckRunRecord run) =>
        dbContext.EpicCheckRuns.Add(new EpicCheckRun
        {
            StartedAt = run.StartedAt,
            FinishedAt = run.FinishedAt,
            Success = run.Success,
            GiveawaysFound = run.GiveawaysFound,
            NewGiveaways = run.NewGiveaways,
            Error = run.Error is { Length: > EpicCheckRun.MaxErrorLength }
                ? run.Error[..EpicCheckRun.MaxErrorLength]
                : run.Error,
        });
}
