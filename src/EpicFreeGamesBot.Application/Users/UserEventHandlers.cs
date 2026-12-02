using EpicFreeGamesBot.Application.Abstractions;
using EpicFreeGamesBot.Application.Bot;
using EpicFreeGamesBot.Application.DomainEvents;
using EpicFreeGamesBot.Application.Giveaways;
using EpicFreeGamesBot.Domain.SeedWork;
using EpicFreeGamesBot.Domain.Settings;
using EpicFreeGamesBot.Domain.Users;

namespace EpicFreeGamesBot.Application.Users;

/// <summary>Новая заявка → всем админам сообщение с кнопками «Одобрить» / «Отклонить» (DESIGN.md §3.3).</summary>
public sealed class UserRegisteredHandler(
    IUserRepository users,
    IBotSettingsRepository settingsRepository,
    AdminNotifier adminNotifier) : IDomainEventHandler<UserRegistered>
{
    public async Task HandleAsync(UserRegistered domainEvent, CancellationToken cancellationToken)
    {
        var user = await users.GetByIdAsync(domainEvent.UserId, cancellationToken);

        // Пользователь мог сразу стать Owner через /claim — тогда заявки нет.
        if (user is null || user.Status != UserStatus.Pending)
        {
            return;
        }

        var settings = await settingsRepository.GetAsync(cancellationToken);
        var createdAt = DisplayTime.Format(user.CreatedAt, settings.TimeZoneId);
        await adminNotifier.NotifyAsync(
            new BotMessage(BotTexts.NewRequest(user, createdAt), Keyboards.ForModeration(user.Id)),
            cancellationToken);
    }
}

/// <summary>Заявка одобрена → приветствие и сразу все текущие раздачи (DESIGN.md §3.3, §5.3).</summary>
public sealed class UserApprovedHandler(
    IUserRepository users,
    IBotSettingsRepository settingsRepository,
    IBotMessenger messenger,
    GiveawayNotifier notifier,
    IUnitOfWork unitOfWork) : IDomainEventHandler<UserApproved>
{
    public async Task HandleAsync(UserApproved domainEvent, CancellationToken cancellationToken)
    {
        var user = await users.GetByIdAsync(domainEvent.UserId, cancellationToken);
        if (user is null)
        {
            return;
        }

        try
        {
            await messenger.SendAsync(
                user.TelegramId, new BotMessage(BotTexts.Html(BotTexts.Approved), ShowMainKeyboard: true), cancellationToken);
        }
        catch (RecipientUnavailableException)
        {
            user.DisableNotifications();
            await unitOfWork.SaveChangesAsync(cancellationToken);
            return;
        }

        var settings = await settingsRepository.GetAsync(cancellationToken);
        await notifier.SendCurrentToNewUserAsync(user, settings, cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);
    }
}

/// <summary>Заявка отклонена → сообщение пользователю.</summary>
public sealed class UserRejectedHandler(IUserRepository users, IBotMessenger messenger)
    : IDomainEventHandler<UserRejected>
{
    public async Task HandleAsync(UserRejected domainEvent, CancellationToken cancellationToken)
    {
        var user = await users.GetByIdAsync(domainEvent.UserId, cancellationToken);
        if (user is not null)
        {
            await messenger.SendAsync(user.TelegramId, new BotMessage(BotTexts.Html(BotTexts.Rejected)), cancellationToken);
        }
    }
}
