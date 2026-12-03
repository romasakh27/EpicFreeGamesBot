using EpicFreeGamesBot.Application.Abstractions;
using EpicFreeGamesBot.Application.Bot;
using EpicFreeGamesBot.Application.DomainEvents;
using EpicFreeGamesBot.Domain.Settings;
using EpicFreeGamesBot.Domain.Users;
using Microsoft.Extensions.Logging;

namespace EpicFreeGamesBot.Application.Admin;

/// <summary>Блокировка снята → пользователю сообщение, что доступ снова открыт.</summary>
public sealed class UserUnblockedHandler(IUserRepository users, IBotMessenger messenger)
    : IDomainEventHandler<UserUnblocked>
{
    public async Task HandleAsync(UserUnblocked domainEvent, CancellationToken cancellationToken)
    {
        var user = await users.GetByIdAsync(domainEvent.UserId, cancellationToken);
        if (user is not null)
        {
            await messenger.SendAsync(
                user.TelegramId, new BotMessage(BotTexts.Html(BotTexts.Unblocked), ShowMainKeyboard: true), cancellationToken);
        }
    }
}

/// <summary>Роль Admin выдана или снята → сообщение пользователю.</summary>
public sealed class UserRoleChangedHandler(IUserRepository users, IBotMessenger messenger)
    : IDomainEventHandler<UserRoleChanged>
{
    public async Task HandleAsync(UserRoleChanged domainEvent, CancellationToken cancellationToken)
    {
        var user = await users.GetByIdAsync(domainEvent.UserId, cancellationToken);
        if (user is not null)
        {
            var text = domainEvent.Role == UserRole.Admin ? BotTexts.AdminGranted : BotTexts.AdminRevoked;
            await messenger.SendAsync(user.TelegramId, new BotMessage(BotTexts.Html(text)), cancellationToken);
        }
    }
}

/// <summary>Новый интервал проверки Epic применяется сразу, без перезапуска (DESIGN.md §7.4, §12 этап 3).</summary>
public sealed class SettingsChangedHandler(IEpicCheckScheduler scheduler, ILogger<SettingsChangedHandler> logger)
    : IDomainEventHandler<SettingsChanged>
{
    public async Task HandleAsync(SettingsChanged domainEvent, CancellationToken cancellationToken)
    {
        logger.LogInformation("Bot settings changed");
        if (domainEvent.IntervalChanged && scheduler.IsEnabled)
        {
            await scheduler.RescheduleAsync(domainEvent.EpicCheckInterval, cancellationToken);
        }
    }
}
