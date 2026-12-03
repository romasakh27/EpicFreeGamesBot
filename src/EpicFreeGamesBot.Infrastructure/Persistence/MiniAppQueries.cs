using EpicFreeGamesBot.Application.Bot;
using EpicFreeGamesBot.Application.MiniApp;
using EpicFreeGamesBot.Domain.Games;
using EpicFreeGamesBot.Domain.Users;
using Microsoft.EntityFrameworkCore;

namespace EpicFreeGamesBot.Infrastructure.Persistence;

/// <summary>Чтение для Mini App: проекции без отслеживания изменений (DESIGN.md §6.4).</summary>
internal sealed class MiniAppQueries(AppDbContext dbContext) : IMiniAppQueries
{
    /// <summary>Внешний ключ <c>user_games.user_id</c> — теневое свойство (в домене связь задаёт агрегат User).</summary>
    private const string UserIdProperty = "UserId";

    public async Task<MiniAppIdentity?> FindIdentityAsync(long telegramId, CancellationToken cancellationToken)
    {
        var row = await dbContext.Users.AsNoTracking()
            .IgnoreAutoIncludes()
            .Where(user => user.TelegramId == telegramId)
            .Select(user => new { user.Id, user.Role, user.Status })
            .FirstOrDefaultAsync(cancellationToken);

        return row is null ? null : new MiniAppIdentity(row.Id, row.Role, row.Status);
    }

    public async Task<IReadOnlyList<MyGameDto>> GetMyGamesAsync(
        Guid userId,
        UserGameStatus status,
        MyGamesSort sort,
        string? search,
        string storeLocale,
        CancellationToken cancellationToken)
    {
        var query =
            from userGame in dbContext.Set<UserGame>().AsNoTracking()
            join game in dbContext.Games.AsNoTracking() on userGame.GameId equals game.Id
            where EF.Property<Guid>(userGame, UserIdProperty) == userId && userGame.Status == status
            select new { game, userGame };

        var normalized = NormalizeSearch(search);
        if (normalized is not null)
        {
            query = query.Where(row => row.game.NormalizedTitle.Contains(normalized));
        }

        query = sort == MyGamesSort.Title
            ? query.OrderBy(row => row.game.NormalizedTitle).ThenBy(row => row.game.Title)
            : query.OrderByDescending(row => row.userGame.AddedAt).ThenBy(row => row.game.NormalizedTitle);

        var rows = await query
            .Select(row => new
            {
                row.game.Id,
                row.game.Title,
                row.game.ImageUrl,
                row.game.PageSlug,
                row.userGame.AddedAt,
                row.userGame.Source,
            })
            .ToListAsync(cancellationToken);

        return rows
            .Select(row => new MyGameDto(
                row.Id,
                row.Title,
                row.ImageUrl,
                GiveawayMessageFormatter.StoreUrl(row.PageSlug, storeLocale),
                row.AddedAt,
                row.Source))
            .ToList();
    }

    public async Task<CatalogPageDto> GetCatalogAsync(
        Guid userId,
        string? search,
        int page,
        int pageSize,
        DateTime now,
        string storeLocale,
        CancellationToken cancellationToken)
    {
        var games = dbContext.Games.AsNoTracking()
            .Where(game => dbContext.Giveaways.Any(giveaway => giveaway.GameId == game.Id));

        var normalized = NormalizeSearch(search);
        if (normalized is not null)
        {
            games = games.Where(game => game.NormalizedTitle.Contains(normalized));
        }

        var total = await games.CountAsync(cancellationToken);

        // Новые сверху: по началу последней раздачи игры.
        var pageGames = await games
            .Select(game => new
            {
                game.Id,
                game.Title,
                game.ImageUrl,
                game.PageSlug,
                LastStartsAt = dbContext.Giveaways
                    .Where(giveaway => giveaway.GameId == game.Id)
                    .Max(giveaway => giveaway.StartsAt),
            })
            .OrderByDescending(game => game.LastStartsAt)
            .ThenBy(game => game.Title)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken);

        var ids = pageGames.Select(game => game.Id).ToList();

        var periods = (await dbContext.Giveaways.AsNoTracking()
                .Where(giveaway => ids.Contains(giveaway.GameId))
                .Select(giveaway => new { giveaway.GameId, giveaway.StartsAt, giveaway.EndsAt })
                .ToListAsync(cancellationToken))
            .ToLookup(giveaway => giveaway.GameId);

        var statuses = await dbContext.Set<UserGame>().AsNoTracking()
            .Where(userGame => EF.Property<Guid>(userGame, UserIdProperty) == userId && ids.Contains(userGame.GameId))
            .ToDictionaryAsync(userGame => userGame.GameId, userGame => userGame.Status, cancellationToken);

        var items = pageGames
            .Select(game =>
            {
                var gameGiveaways = periods[game.Id]
                    .OrderByDescending(giveaway => giveaway.StartsAt)
                    .Select(giveaway => new GiveawayPeriodDto(giveaway.StartsAt, giveaway.EndsAt))
                    .ToList();

                return new CatalogGameDto(
                    game.Id,
                    game.Title,
                    game.ImageUrl,
                    GiveawayMessageFormatter.StoreUrl(game.PageSlug, storeLocale),
                    gameGiveaways,
                    gameGiveaways.Any(giveaway => giveaway.StartsAt <= now && now < giveaway.EndsAt),
                    statuses.TryGetValue(game.Id, out var status) ? status : null);
            })
            .ToList();

        return new CatalogPageDto(items, page, pageSize, total);
    }

    /// <summary>Поиск — по нормализованному названию: без регистра, ™/®/© и пунктуации (DESIGN.md §5.2).</summary>
    private static string? NormalizeSearch(string? search)
    {
        if (string.IsNullOrWhiteSpace(search))
        {
            return null;
        }

        var normalized = TitleNormalizer.Normalize(search);
        return normalized.Length == 0 ? null : normalized;
    }
}
