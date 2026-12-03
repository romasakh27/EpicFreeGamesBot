using EpicFreeGamesBot.Application.Admin;
using EpicFreeGamesBot.Application.Bot.Commands;
using EpicFreeGamesBot.Application.DomainEvents;
using EpicFreeGamesBot.Application.Giveaways;
using EpicFreeGamesBot.Application.Owner;
using EpicFreeGamesBot.Application.Users;
using EpicFreeGamesBot.Domain.Settings;
using EpicFreeGamesBot.Domain.Users;
using Mediator;
using Microsoft.Extensions.DependencyInjection;

namespace EpicFreeGamesBot.Application;

public static class DependencyInjection
{
    /// <summary>
    /// Сервисы слоя Application. Регистрацию обработчиков команд генерирует Mediator
    /// (вызов <c>AddMediator</c> — в Host, где подключён его source generator).
    /// </summary>
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        services.AddSingleton(TimeProvider.System);
        services.AddSingleton<OwnerClaimCodeStore>();
        services.AddSingleton<AppInfo>();

        services.AddScoped<CurrentUserContext>();
        services.AddScoped(typeof(IPipelineBehavior<,>), typeof(AccessGateBehavior<,>));

        services.AddScoped<GiveawayNotifier>();
        services.AddScoped<AdminNotifier>();
        services.AddScoped<EpicCheckService>();

        services.AddScoped<IDomainEventDispatcher, DomainEventDispatcher>();
        services.AddScoped<IDomainEventHandler<UserRegistered>, UserRegisteredHandler>();
        services.AddScoped<IDomainEventHandler<UserApproved>, UserApprovedHandler>();
        services.AddScoped<IDomainEventHandler<UserRejected>, UserRejectedHandler>();
        services.AddScoped<IDomainEventHandler<UserUnblocked>, UserUnblockedHandler>();
        services.AddScoped<IDomainEventHandler<UserRoleChanged>, UserRoleChangedHandler>();
        services.AddScoped<IDomainEventHandler<SettingsChanged>, SettingsChangedHandler>();

        return services;
    }
}
