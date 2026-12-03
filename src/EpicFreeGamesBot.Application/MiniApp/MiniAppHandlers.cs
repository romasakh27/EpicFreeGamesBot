using EpicFreeGamesBot.Domain.Games;
using EpicFreeGamesBot.Domain.SeedWork;
using EpicFreeGamesBot.Domain.Settings;
using EpicFreeGamesBot.Domain.Users;
using Mediator;

namespace EpicFreeGamesBot.Application.MiniApp;

// Сценарии Mini App (DESIGN.md §4.3). Пользователь уже опознан по initData и одобрен (проверка — в Host),
// сюда приходит его внутренний id. Источник правды — БД: кнопки в чате и Mini App меняют одни и те же записи.

public sealed record GetMeQuery(Guid UserId) : IQuery<MeDto?>;

public sealed record SetNotificationsCommand(Guid UserId, bool Enabled) : ICommand<MiniAppResult>;

public sealed record GetMyGamesQuery(Guid UserId, UserGameStatus Status, MyGamesSort Sort, string? Search)
    : IQuery<IReadOnlyList<MyGameDto>>;

public sealed record SetMyGameStatusCommand(Guid UserId, Guid GameId, UserGameStatus Status) : ICommand<MiniAppResult>;

public sealed record ClearMyGameStatusCommand(Guid UserId, Guid GameId) : ICommand<MiniAppResult>;

public sealed record GetCatalogQuery(Guid UserId, string? Search, int Page) : IQuery<CatalogPageDto>;

public enum MiniAppResult
{
    Ok,
    UserNotFound,
    GameNotFound,

    /// <summary>Пользователь потерял доступ между аутентификацией и действием.</summary>
    Forbidden,
}

public sealed class GetMeQueryHandler(IUserRepository users, IBotSettingsRepository settings)
    : IQueryHandler<GetMeQuery, MeDto?>
{
    public async ValueTask<MeDto?> Handle(GetMeQuery query, CancellationToken cancellationToken)
    {
        var user = await users.GetByIdAsync(query.UserId, cancellationToken);
        if (user is null)
        {
            return null;
        }

        var current = await settings.GetAsync(cancellationToken);
        return new MeDto(
            user.Id,
            user.Name,
            user.Username,
            user.Role.Name.ToLowerInvariant(),
            user.NotificationsEnabled,
            current.TimeZoneId);
    }
}

/// <summary>Переключатель «Получать уведомления о раздачах» (DESIGN.md §4.3, §4.6).</summary>
public sealed class SetNotificationsCommandHandler(IUserRepository users, IUnitOfWork unitOfWork)
    : ICommandHandler<SetNotificationsCommand, MiniAppResult>
{
    public async ValueTask<MiniAppResult> Handle(SetNotificationsCommand command, CancellationToken cancellationToken)
    {
        var user = await users.GetByIdAsync(command.UserId, cancellationToken);
        if (user is null)
        {
            return MiniAppResult.UserNotFound;
        }

        if (!user.IsApproved)
        {
            return MiniAppResult.Forbidden;
        }

        if (command.Enabled)
        {
            user.EnableNotifications();
        }
        else
        {
            user.DisableNotifications();
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);
        return MiniAppResult.Ok;
    }
}

public sealed class GetMyGamesQueryHandler(IMiniAppQueries queries, IBotSettingsRepository settings)
    : IQueryHandler<GetMyGamesQuery, IReadOnlyList<MyGameDto>>
{
    public async ValueTask<IReadOnlyList<MyGameDto>> Handle(GetMyGamesQuery query, CancellationToken cancellationToken)
    {
        var current = await settings.GetAsync(cancellationToken);
        return await queries.GetMyGamesAsync(
            query.UserId, query.Status, query.Sort, query.Search, current.EpicLocale, cancellationToken);
    }
}

/// <summary>
/// Добавить игру в коллекцию или игнор либо перенести между списками. Повтор с тем же статусом безопасен.
/// Источник новой записи — <see cref="GameSource.Catalog"/>; у существующей источник сохраняется.
/// </summary>
public sealed class SetMyGameStatusCommandHandler(
    IUserRepository users,
    IGameRepository games,
    IUnitOfWork unitOfWork,
    TimeProvider time) : ICommandHandler<SetMyGameStatusCommand, MiniAppResult>
{
    public async ValueTask<MiniAppResult> Handle(SetMyGameStatusCommand command, CancellationToken cancellationToken)
    {
        var user = await users.GetByIdAsync(command.UserId, cancellationToken);
        if (user is null)
        {
            return MiniAppResult.UserNotFound;
        }

        if (!user.IsApproved)
        {
            return MiniAppResult.Forbidden;
        }

        if (await games.GetByIdAsync(command.GameId, cancellationToken) is null)
        {
            return MiniAppResult.GameNotFound;
        }

        user.SetGameStatus(command.GameId, command.Status, GameSource.Catalog, time.GetUtcNow().UtcDateTime);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return MiniAppResult.Ok;
    }
}

/// <summary>Убрать статус («удалить из списка»). Если статуса не было — тоже успех.</summary>
public sealed class ClearMyGameStatusCommandHandler(IUserRepository users, IUnitOfWork unitOfWork)
    : ICommandHandler<ClearMyGameStatusCommand, MiniAppResult>
{
    public async ValueTask<MiniAppResult> Handle(ClearMyGameStatusCommand command, CancellationToken cancellationToken)
    {
        var user = await users.GetByIdAsync(command.UserId, cancellationToken);
        if (user is null)
        {
            return MiniAppResult.UserNotFound;
        }

        if (!user.IsApproved)
        {
            return MiniAppResult.Forbidden;
        }

        if (user.ClearGameStatus(command.GameId))
        {
            await unitOfWork.SaveChangesAsync(cancellationToken);
        }

        return MiniAppResult.Ok;
    }
}

public sealed class GetCatalogQueryHandler(IMiniAppQueries queries, IBotSettingsRepository settings, TimeProvider time)
    : IQueryHandler<GetCatalogQuery, CatalogPageDto>
{
    public const int PageSize = 20;

    public async ValueTask<CatalogPageDto> Handle(GetCatalogQuery query, CancellationToken cancellationToken)
    {
        var current = await settings.GetAsync(cancellationToken);
        return await queries.GetCatalogAsync(
            query.UserId,
            query.Search,
            Math.Max(1, query.Page),
            PageSize,
            time.GetUtcNow().UtcDateTime,
            current.EpicLocale,
            cancellationToken);
    }
}
