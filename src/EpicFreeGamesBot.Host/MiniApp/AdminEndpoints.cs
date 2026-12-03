using System.Security.Claims;
using EpicFreeGamesBot.Application.Admin;
using EpicFreeGamesBot.Domain.SeedWork;
using EpicFreeGamesBot.Domain.Settings;
using EpicFreeGamesBot.Domain.Users;
using Mediator;
using Microsoft.AspNetCore.Http.HttpResults;

namespace EpicFreeGamesBot.Host.MiniApp;

/// <summary>
/// API админ-панели Mini App (DESIGN.md §4.4, §7.3), префикс <c>/api/admin</c>.
/// Admin и Owner: заявки, пользователи, статус бота, «Проверить Epic сейчас». Только Owner: роли и настройки.
/// Режим обслуживания админов не касается, поэтому фильтр обслуживания здесь не нужен.
/// </summary>
public static class AdminEndpoints
{
    public sealed record StatusRequest(string? Status);

    public sealed record RoleRequest(string? Role);

    public sealed record SettingsRequest(
        int? EpicCheckIntervalMinutes,
        string? EpicCountry,
        string? EpicLocale,
        string? TimeZoneId,
        bool? RegistrationOpen,
        bool? MaintenanceMode);

    /// <summary>Статусы, которые админ может выставить (вернуть в Pending нельзя).</summary>
    private static readonly UserStatus[] SettableStatuses = [UserStatus.Approved, UserStatus.Rejected, UserStatus.Blocked];

    /// <summary>Роли, которые Owner может выдать (Owner так не передаётся).</summary>
    private static readonly UserRole[] SettableRoles = [UserRole.User, UserRole.Admin];

    public static IEndpointRouteBuilder MapAdminApi(this IEndpointRouteBuilder app)
    {
        var admin = app.MapGroup("/api/admin").RequireAuthorization(MiniAppPolicies.Admin);

        admin.MapGet("/users", GetUsers);
        admin.MapPatch("/users/{userId:guid}/status", ChangeStatus);
        admin.MapPatch("/users/{userId:guid}/role", ChangeRole).RequireAuthorization(MiniAppPolicies.Owner);
        admin.MapGet("/status", GetStatus);
        admin.MapPost("/epic-check", TriggerEpicCheck);
        admin.MapGet("/settings", GetSettings).RequireAuthorization(MiniAppPolicies.Owner);
        admin.MapPut("/settings", UpdateSettings).RequireAuthorization(MiniAppPolicies.Owner);

        return app;
    }

    private static async Task<IResult> GetUsers(string? status, ISender sender, CancellationToken cancellationToken)
    {
        UserStatus? filter = null;
        if (status is not null)
        {
            filter = Parse<UserStatus>(status, Enumeration.GetAll<UserStatus>());
            if (filter is null)
            {
                return Invalid("status", "Ожидается pending, approved, rejected или blocked.");
            }
        }

        return TypedResults.Ok(await sender.Send(new GetAdminUsersQuery(filter), cancellationToken));
    }

    private static async Task<IResult> ChangeStatus(
        Guid userId, StatusRequest request, ClaimsPrincipal principal, ISender sender, CancellationToken cancellationToken)
    {
        if (Parse(request.Status, SettableStatuses) is not { } status)
        {
            return Invalid("status", "Ожидается approved, rejected или blocked.");
        }

        return ToResult(await sender.Send(new ChangeUserStatusCommand(ActorId(principal), userId, status), cancellationToken));
    }

    private static async Task<IResult> ChangeRole(
        Guid userId, RoleRequest request, ClaimsPrincipal principal, ISender sender, CancellationToken cancellationToken)
    {
        if (Parse(request.Role, SettableRoles) is not { } role)
        {
            return Invalid("role", "Ожидается user или admin.");
        }

        return ToResult(await sender.Send(new ChangeUserRoleCommand(ActorId(principal), userId, role), cancellationToken));
    }

    private static async Task<Ok<BotStatusDto>> GetStatus(ISender sender, CancellationToken cancellationToken) =>
        TypedResults.Ok(await sender.Send(new GetBotStatusQuery(), cancellationToken));

    /// <summary>Проверка идёт в фоне: ответ 202 сразу, результат — в «Статусе бота».</summary>
    private static async Task<IResult> TriggerEpicCheck(ISender sender, CancellationToken cancellationToken) =>
        await sender.Send(new TriggerEpicCheckCommand(), cancellationToken)
            ? TypedResults.Accepted((string?)null)
            : TypedResults.Problem(
                "Планировщик проверок выключен (Scheduler:Enabled=false).", statusCode: StatusCodes.Status503ServiceUnavailable);

    private static async Task<Ok<SettingsDto>> GetSettings(ISender sender, CancellationToken cancellationToken) =>
        TypedResults.Ok(await sender.Send(new GetSettingsQuery(), cancellationToken));

    private static async Task<IResult> UpdateSettings(
        SettingsRequest request, ClaimsPrincipal principal, ISender sender, CancellationToken cancellationToken)
    {
        if (request is not
            {
                EpicCheckIntervalMinutes: { } minutes,
                EpicCountry: { } country,
                EpicLocale: { } locale,
                TimeZoneId: { } timeZone,
                RegistrationOpen: { } registrationOpen,
                MaintenanceMode: { } maintenanceMode,
            })
        {
            return Invalid("settings", "Нужны все поля настроек.");
        }

        var values = new BotSettingsValues(
            TimeSpan.FromMinutes(minutes), country.Trim().ToUpperInvariant(), locale.Trim(), timeZone.Trim(), registrationOpen, maintenanceMode);
        var result = await sender.Send(new UpdateSettingsCommand(ActorId(principal), values), cancellationToken);

        if (result.Forbidden)
        {
            return TypedResults.Forbid();
        }

        return result.Settings is { } settings
            ? TypedResults.Ok(settings)
            : TypedResults.ValidationProblem(result.Errors.ToDictionary(error => error.Key, error => new[] { error.Value }));
    }

    private static Guid ActorId(ClaimsPrincipal principal) =>
        principal.GetUserId() ?? throw new InvalidOperationException("Authorized Mini App user has no id claim.");

    private static IResult ToResult(AdminResult result) => result switch
    {
        AdminResult.Ok => TypedResults.NoContent(),
        AdminResult.UserNotFound => TypedResults.Problem("Пользователь не найден.", statusCode: StatusCodes.Status404NotFound),
        AdminResult.Forbidden => TypedResults.Problem(
            "Недостаточно прав для этого действия.", statusCode: StatusCodes.Status403Forbidden),
        AdminResult.InvalidTransition => TypedResults.Problem(
            "Такое изменение недоступно для текущего статуса пользователя.", statusCode: StatusCodes.Status409Conflict),
        _ => throw new ArgumentOutOfRangeException(nameof(result), result, null),
    };

    private static ValidationProblem Invalid(string field, string message) =>
        TypedResults.ValidationProblem(new Dictionary<string, string[]> { [field] = [message] });

    /// <summary>Значение «умного перечисления» по имени без учёта регистра, только из разрешённых.</summary>
    private static T? Parse<T>(string? value, IEnumerable<T> allowed)
        where T : Enumeration =>
        value is null ? null : allowed.FirstOrDefault(item => string.Equals(item.Name, value.Trim(), StringComparison.OrdinalIgnoreCase));
}
