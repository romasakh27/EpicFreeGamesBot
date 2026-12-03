using System.Security.Claims;
using EpicFreeGamesBot.Application.MiniApp;
using EpicFreeGamesBot.Domain.Settings;
using EpicFreeGamesBot.Domain.Users;
using Mediator;
using Microsoft.AspNetCore.Http.HttpResults;

namespace EpicFreeGamesBot.Host.MiniApp;

/// <summary>API пользовательской части Mini App (DESIGN.md §4.3, §7.3), префикс <c>/api</c>.</summary>
public static partial class MiniAppEndpoints
{
    public sealed record NotificationsRequest(bool? Enabled);

    public sealed record GameStatusRequest(UserGameStatus? Status);

    public static IEndpointRouteBuilder MapMiniAppApi(this IEndpointRouteBuilder app)
    {
        var api = app.MapGroup("/api")
            .RequireAuthorization(MiniAppPolicies.User)
            .AddEndpointFilter(MaintenanceFilter);

        api.MapGet("/me", GetMe);
        api.MapPatch("/me/notifications", SetNotifications);
        api.MapGet("/my/games", GetMyGames);
        api.MapPut("/my/games/{gameId:guid}", SetGameStatus);
        api.MapDelete("/my/games/{gameId:guid}", ClearGameStatus);
        api.MapGet("/giveaways", GetCatalog);
        MapExcel(api);

        return app;
    }

    private static async Task<Results<Ok<MeDto>, NotFound>> GetMe(
        ClaimsPrincipal principal, ISender sender, CancellationToken cancellationToken) =>
        await sender.Send(new GetMeQuery(UserId(principal)), cancellationToken) is { } me
            ? TypedResults.Ok(me)
            : TypedResults.NotFound();

    private static async Task<IResult> SetNotifications(
        NotificationsRequest request, ClaimsPrincipal principal, ISender sender, CancellationToken cancellationToken)
    {
        if (request.Enabled is not { } enabled)
        {
            return Invalid("enabled", "Укажите enabled: true или false.");
        }

        return ToResult(await sender.Send(new SetNotificationsCommand(UserId(principal), enabled), cancellationToken));
    }

    private static async Task<IResult> GetMyGames(
        string? status,
        string? sort,
        string? q,
        ClaimsPrincipal principal,
        ISender sender,
        CancellationToken cancellationToken)
    {
        if (!TryParse<UserGameStatus>(status, out var gameStatus))
        {
            return Invalid("status", "Ожидается collection или ignored.");
        }

        var gamesSort = MyGamesSort.Added;
        if (sort is not null && !TryParse(sort, out gamesSort))
        {
            return Invalid("sort", "Ожидается added или title.");
        }

        var games = await sender.Send(new GetMyGamesQuery(UserId(principal), gameStatus, gamesSort, q), cancellationToken);
        return TypedResults.Ok(games);
    }

    private static async Task<IResult> SetGameStatus(
        Guid gameId,
        GameStatusRequest request,
        ClaimsPrincipal principal,
        ISender sender,
        CancellationToken cancellationToken)
    {
        if (request.Status is not { } status || !Enum.IsDefined(status))
        {
            return Invalid("status", "Ожидается collection или ignored.");
        }

        return ToResult(await sender.Send(new SetMyGameStatusCommand(UserId(principal), gameId, status), cancellationToken));
    }

    private static async Task<IResult> ClearGameStatus(
        Guid gameId, ClaimsPrincipal principal, ISender sender, CancellationToken cancellationToken) =>
        ToResult(await sender.Send(new ClearMyGameStatusCommand(UserId(principal), gameId), cancellationToken));

    private static async Task<Ok<CatalogPageDto>> GetCatalog(
        string? q, int? page, ClaimsPrincipal principal, ISender sender, CancellationToken cancellationToken) =>
        TypedResults.Ok(await sender.Send(new GetCatalogQuery(UserId(principal), q, page ?? 1), cancellationToken));

    /// <summary>Режим обслуживания (DESIGN.md §4.1): Mini App, как и бот, доступен только Admin и Owner.</summary>
    private static async ValueTask<object?> MaintenanceFilter(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        var http = context.HttpContext;
        if (!http.User.IsInRole(UserRole.Admin.Name) && !http.User.IsInRole(UserRole.Owner.Name))
        {
            var settings = await http.RequestServices.GetRequiredService<IBotSettingsRepository>()
                .GetAsync(http.RequestAborted);
            if (settings.MaintenanceMode)
            {
                return TypedResults.Problem(
                    "Бот временно недоступен. Попробуйте позже.", statusCode: StatusCodes.Status503ServiceUnavailable);
            }
        }

        return await next(context);
    }

    /// <summary>Политика <see cref="MiniAppPolicies.User"/> гарантирует, что пользователь найден и одобрен.</summary>
    private static Guid UserId(ClaimsPrincipal principal) =>
        principal.GetUserId() ?? throw new InvalidOperationException("Authorized Mini App user has no id claim.");

    private static IResult ToResult(MiniAppResult result) => result switch
    {
        MiniAppResult.Ok => TypedResults.NoContent(),
        MiniAppResult.GameNotFound => TypedResults.Problem("Игра не найдена.", statusCode: StatusCodes.Status404NotFound),
        MiniAppResult.UserNotFound or MiniAppResult.Forbidden => TypedResults.Forbid(),
        _ => throw new ArgumentOutOfRangeException(nameof(result), result, null),
    };

    private static ValidationProblem Invalid(string field, string message) =>
        TypedResults.ValidationProblem(new Dictionary<string, string[]> { [field] = [message] });

    /// <summary>Значение перечисления строго по имени, без учёта регистра (числа и списки через запятую не принимаются).</summary>
    private static bool TryParse<TEnum>(string? value, out TEnum result)
        where TEnum : struct, Enum
    {
        foreach (var candidate in Enum.GetValues<TEnum>())
        {
            if (string.Equals(candidate.ToString(), value, StringComparison.OrdinalIgnoreCase))
            {
                result = candidate;
                return true;
            }
        }

        result = default;
        return false;
    }
}
