using System.Globalization;
using System.Security.Claims;
using System.Text.Encodings.Web;
using EpicFreeGamesBot.Application.MiniApp;
using EpicFreeGamesBot.Infrastructure.Telegram;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Options;

namespace EpicFreeGamesBot.Host.MiniApp;

public sealed class TelegramInitDataAuthenticationOptions : AuthenticationSchemeOptions
{
    /// <summary>Срок жизни <c>initData</c> (DESIGN.md §7.3).</summary>
    public TimeSpan MaxAge { get; set; } = TimeSpan.FromHours(24);
}

/// <summary>Claims пользователя Mini App. Роль — стандартный <see cref="ClaimTypes.Role"/>.</summary>
public static class MiniAppClaims
{
    public const string TelegramId = "telegram_id";

    public const string Status = "status";

    /// <summary>Внутренний id пользователя бота или <c>null</c>, если такого пользователя нет.</summary>
    public static Guid? GetUserId(this ClaimsPrincipal principal) =>
        Guid.TryParse(principal.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : null;
}

/// <summary>
/// Аутентификация Mini App: заголовок <c>Authorization: tma &lt;initData&gt;</c> (DESIGN.md §7.3).
/// Подпись и свежесть проверяет <see cref="TelegramInitData"/>; затем пользователь ищется по Telegram id.
/// Подлинный, но не одобренный (или неизвестный) пользователь аутентифицируется, а доступ ему закрывает
/// политика авторизации — так фронт получает 403 «нет доступа», а не 401 «плохая подпись».
/// </summary>
public sealed class TelegramInitDataAuthenticationHandler(
    IOptionsMonitor<TelegramInitDataAuthenticationOptions> options,
    ILoggerFactory loggerFactory,
    UrlEncoder encoder,
    IOptions<TelegramOptions> telegram,
    IMiniAppQueries queries,
    TimeProvider time)
    : AuthenticationHandler<TelegramInitDataAuthenticationOptions>(options, loggerFactory, encoder)
{
    public const string SchemeName = "TelegramInitData";

    private const string Prefix = "tma ";

    protected override async Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        string? header = Request.Headers.Authorization;
        if (header is null || !header.StartsWith(Prefix, StringComparison.OrdinalIgnoreCase))
        {
            return AuthenticateResult.NoResult();
        }

        var botToken = telegram.Value.BotToken;
        if (string.IsNullOrWhiteSpace(botToken))
        {
            return AuthenticateResult.Fail("Telegram bot token is not configured.");
        }

        // initData целиком в лог не пишем (DESIGN.md §10) — только причину отказа.
        var result = TelegramInitData.Validate(header[Prefix.Length..].Trim(), botToken, time.GetUtcNow(), Options.MaxAge);
        if (!result.IsValid)
        {
            Logger.LogInformation("Mini App request rejected: init data {Error}", result.Error);
            return AuthenticateResult.Fail($"Invalid init data: {result.Error}.");
        }

        var telegramId = result.User!.Id;
        var claims = new List<Claim>
        {
            new(MiniAppClaims.TelegramId, telegramId.ToString(CultureInfo.InvariantCulture)),
        };

        var identity = await queries.FindIdentityAsync(telegramId, Context.RequestAborted);
        if (identity is not null)
        {
            claims.Add(new Claim(ClaimTypes.NameIdentifier, identity.UserId.ToString()));
            claims.Add(new Claim(ClaimTypes.Role, identity.Role.Name));
            claims.Add(new Claim(MiniAppClaims.Status, identity.Status.Name));
        }

        var principal = new ClaimsPrincipal(new ClaimsIdentity(claims, SchemeName));
        return AuthenticateResult.Success(new AuthenticationTicket(principal, SchemeName));
    }
}
