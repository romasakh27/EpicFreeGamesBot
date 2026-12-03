using EpicFreeGamesBot.Application.Abstractions;
using EpicFreeGamesBot.Domain.SeedWork;
using EpicFreeGamesBot.Domain.Settings;
using EpicFreeGamesBot.Domain.Users;
using Mediator;

namespace EpicFreeGamesBot.Application.Admin;

// Сценарии админ-панели Mini App (DESIGN.md §4.4). Роль проверяет политика авторизации в Host,
// но правила «кто над кем может действовать» (§6.2) — в агрегате User: сюда приходит id того, кто действует.

public sealed record GetAdminUsersQuery(UserStatus? Status) : IQuery<IReadOnlyList<AdminUserDto>>;

public sealed record ChangeUserStatusCommand(Guid ActorId, Guid UserId, UserStatus Status) : ICommand<AdminResult>;

public sealed record ChangeUserRoleCommand(Guid ActorId, Guid UserId, UserRole Role) : ICommand<AdminResult>;

public sealed record GetBotStatusQuery : IQuery<BotStatusDto>;

/// <summary>«Проверить Epic сейчас». Ответ — <c>false</c>, если планировщик выключен.</summary>
public sealed record TriggerEpicCheckCommand : ICommand<bool>;

public sealed record GetSettingsQuery : IQuery<SettingsDto>;

public sealed record UpdateSettingsCommand(Guid ActorId, BotSettingsValues Values) : ICommand<UpdateSettingsResult>;

public enum AdminResult
{
    Ok,
    UserNotFound,

    /// <summary>Нет права (например, Admin меняет роль, действие над собой или над Owner).</summary>
    Forbidden,

    /// <summary>Такой переход статуса или роли не предусмотрен.</summary>
    InvalidTransition,
}

/// <summary>Итог сохранения настроек: ошибки проверки по полям или новые настройки.</summary>
public sealed record UpdateSettingsResult(SettingsDto? Settings, IReadOnlyDictionary<string, string> Errors, bool Forbidden = false)
{
    public bool Succeeded => Settings is not null;
}

public sealed class GetAdminUsersQueryHandler(IAdminQueries queries)
    : IQueryHandler<GetAdminUsersQuery, IReadOnlyList<AdminUserDto>>
{
    public async ValueTask<IReadOnlyList<AdminUserDto>> Handle(GetAdminUsersQuery query, CancellationToken cancellationToken) =>
        await queries.GetUsersAsync(query.Status, cancellationToken);
}

/// <summary>
/// Одобрить, отклонить, заблокировать или разблокировать (DESIGN.md §3.2). Сообщение пользователю отправят
/// обработчики доменных событий после сохранения — так же, как при нажатии кнопок в чате.
/// </summary>
public sealed class ChangeUserStatusCommandHandler(IUserRepository users, IUnitOfWork unitOfWork, TimeProvider time)
    : ICommandHandler<ChangeUserStatusCommand, AdminResult>
{
    public async ValueTask<AdminResult> Handle(ChangeUserStatusCommand command, CancellationToken cancellationToken)
    {
        var actor = await users.GetByIdAsync(command.ActorId, cancellationToken);
        var target = await users.GetByIdAsync(command.UserId, cancellationToken);
        if (actor is null)
        {
            return AdminResult.Forbidden;
        }

        if (target is null)
        {
            return AdminResult.UserNotFound;
        }

        var result = target.ChangeStatus(actor, command.Status, time.GetUtcNow().UtcDateTime);
        return await AdminResults.SaveAsync(result, unitOfWork, cancellationToken);
    }
}

/// <summary>Выдать или снять роль Admin — только Owner (DESIGN.md §3.1).</summary>
public sealed class ChangeUserRoleCommandHandler(IUserRepository users, IUnitOfWork unitOfWork)
    : ICommandHandler<ChangeUserRoleCommand, AdminResult>
{
    public async ValueTask<AdminResult> Handle(ChangeUserRoleCommand command, CancellationToken cancellationToken)
    {
        var actor = await users.GetByIdAsync(command.ActorId, cancellationToken);
        var target = await users.GetByIdAsync(command.UserId, cancellationToken);
        if (actor is null)
        {
            return AdminResult.Forbidden;
        }

        if (target is null)
        {
            return AdminResult.UserNotFound;
        }

        return await AdminResults.SaveAsync(target.ChangeRole(actor, command.Role), unitOfWork, cancellationToken);
    }
}

internal static class AdminResults
{
    public static async Task<AdminResult> SaveAsync(
        UserChangeResult result, IUnitOfWork unitOfWork, CancellationToken cancellationToken)
    {
        switch (result)
        {
            case UserChangeResult.Changed:
                await unitOfWork.SaveChangesAsync(cancellationToken);
                return AdminResult.Ok;
            case UserChangeResult.Unchanged:
                return AdminResult.Ok;
            case UserChangeResult.Forbidden:
                return AdminResult.Forbidden;
            case UserChangeResult.InvalidTransition:
                return AdminResult.InvalidTransition;
            default:
                throw new ArgumentOutOfRangeException(nameof(result), result, null);
        }
    }
}

public sealed class GetBotStatusQueryHandler(
    IAdminQueries queries,
    IBotSettingsRepository settingsRepository,
    IEpicCheckScheduler scheduler,
    AppInfo appInfo,
    TimeProvider time) : IQueryHandler<GetBotStatusQuery, BotStatusDto>
{
    /// <summary>Сколько последних ошибок проверки показывать.</summary>
    public const int RecentErrorsCount = 5;

    public async ValueTask<BotStatusDto> Handle(GetBotStatusQuery query, CancellationToken cancellationToken)
    {
        var settings = await settingsRepository.GetAsync(cancellationToken);
        return new BotStatusDto(
            appInfo.Version,
            appInfo.StartedAt,
            scheduler.IsEnabled,
            await scheduler.IsCheckRunningAsync(cancellationToken),
            (int)settings.EpicCheckInterval.TotalMinutes,
            await scheduler.GetNextCheckAsync(cancellationToken),
            await queries.GetLastCheckAsync(cancellationToken),
            await queries.GetRecentErrorsAsync(RecentErrorsCount, cancellationToken),
            await queries.GetCountsAsync(time.GetUtcNow().UtcDateTime, cancellationToken));
    }
}

public sealed class TriggerEpicCheckCommandHandler(IEpicCheckScheduler scheduler)
    : ICommandHandler<TriggerEpicCheckCommand, bool>
{
    public async ValueTask<bool> Handle(TriggerEpicCheckCommand command, CancellationToken cancellationToken) =>
        await scheduler.TriggerNowAsync(cancellationToken);
}

public sealed class GetSettingsQueryHandler(IBotSettingsRepository settingsRepository)
    : IQueryHandler<GetSettingsQuery, SettingsDto>
{
    public async ValueTask<SettingsDto> Handle(GetSettingsQuery query, CancellationToken cancellationToken) =>
        SettingsMapping.ToDto(await settingsRepository.GetAsync(cancellationToken));
}

/// <summary>
/// Настройки меняет только Owner (DESIGN.md §8.2). Новый интервал проверки Epic применяет обработчик
/// события <see cref="SettingsChanged"/> — без перезапуска.
/// </summary>
public sealed class UpdateSettingsCommandHandler(
    IUserRepository users,
    IBotSettingsRepository settingsRepository,
    IUnitOfWork unitOfWork,
    TimeProvider time) : ICommandHandler<UpdateSettingsCommand, UpdateSettingsResult>
{
    private static readonly IReadOnlyDictionary<string, string> NoErrors = new Dictionary<string, string>();

    public async ValueTask<UpdateSettingsResult> Handle(UpdateSettingsCommand command, CancellationToken cancellationToken)
    {
        var actor = await users.GetByIdAsync(command.ActorId, cancellationToken);
        if (actor is not { IsOwner: true, IsApproved: true })
        {
            return new UpdateSettingsResult(null, NoErrors, Forbidden: true);
        }

        var errors = BotSettings.Validate(command.Values);
        if (errors.Count > 0)
        {
            return new UpdateSettingsResult(null, errors);
        }

        var settings = await settingsRepository.GetAsync(cancellationToken);
        if (settings.Update(command.Values, time.GetUtcNow().UtcDateTime))
        {
            await unitOfWork.SaveChangesAsync(cancellationToken);
        }

        return new UpdateSettingsResult(SettingsMapping.ToDto(settings), NoErrors);
    }
}

internal static class SettingsMapping
{
    public static SettingsDto ToDto(BotSettings settings) => new(
        (int)settings.EpicCheckInterval.TotalMinutes,
        settings.EpicCountry,
        settings.EpicLocale,
        settings.TimeZoneId,
        settings.RegistrationOpen,
        settings.MaintenanceMode,
        settings.UpdatedAt);
}
