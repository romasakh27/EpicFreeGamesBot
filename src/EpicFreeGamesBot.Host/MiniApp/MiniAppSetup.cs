using System.Text.Json;
using System.Text.Json.Serialization;
using EpicFreeGamesBot.Domain.Users;
using EpicFreeGamesBot.Infrastructure.Telegram;

namespace EpicFreeGamesBot.Host.MiniApp;

/// <summary>Политики доступа Mini App (DESIGN.md §3.1, §7.3).</summary>
public static class MiniAppPolicies
{
    /// <summary>Любой одобренный пользователь.</summary>
    public const string User = nameof(User);

    /// <summary>Одобренный Admin или Owner (админ-панель, этап 3).</summary>
    public const string Admin = nameof(Admin);

    /// <summary>Только Owner (настройки, роли — этап 3).</summary>
    public const string Owner = nameof(Owner);
}

public static class MiniAppSetup
{
    /// <summary>Заголовки, которые фронт с GitHub Pages шлёт в API через ngrok.</summary>
    private static readonly string[] AllowedHeaders = ["Authorization", "Content-Type", "ngrok-skip-browser-warning"];

    private static readonly string[] AllowedMethods = ["GET", "PUT", "PATCH", "DELETE"];

    public static IServiceCollection AddMiniApp(this IServiceCollection services, IConfiguration configuration)
    {
        services
            .AddAuthentication(TelegramInitDataAuthenticationHandler.SchemeName)
            .AddScheme<TelegramInitDataAuthenticationOptions, TelegramInitDataAuthenticationHandler>(
                TelegramInitDataAuthenticationHandler.SchemeName, _ => { });

        services.AddAuthorizationBuilder()
            .AddPolicy(MiniAppPolicies.User, policy => policy
                .RequireAuthenticatedUser()
                .RequireClaim(MiniAppClaims.Status, UserStatus.Approved.Name))
            .AddPolicy(MiniAppPolicies.Admin, policy => policy
                .RequireAuthenticatedUser()
                .RequireClaim(MiniAppClaims.Status, UserStatus.Approved.Name)
                .RequireRole(UserRole.Admin.Name, UserRole.Owner.Name))
            .AddPolicy(MiniAppPolicies.Owner, policy => policy
                .RequireAuthenticatedUser()
                .RequireClaim(MiniAppClaims.Status, UserStatus.Approved.Name)
                .RequireRole(UserRole.Owner.Name));

        // CORS: только адрес фронта из MiniApp:Url (DESIGN.md §7.3). Без адреса — ни одного origin.
        var origin = configuration.GetSection(MiniAppOptions.SectionName).Get<MiniAppOptions>()?.GetOrigin();
        services.AddCors(options => options.AddDefaultPolicy(policy =>
        {
            if (origin is not null)
            {
                policy.WithOrigins(origin)
                    .WithHeaders(AllowedHeaders)
                    .WithMethods(AllowedMethods)
                    .SetPreflightMaxAge(TimeSpan.FromHours(1));
            }
        }));

        // Перечисления в JSON — строками в camelCase: "collection", "ignored", "giveaway"…
        services.ConfigureHttpJsonOptions(options => options.SerializerOptions.Converters.Add(
            new JsonStringEnumConverter(JsonNamingPolicy.CamelCase, allowIntegerValues: false)));

        return services;
    }
}
