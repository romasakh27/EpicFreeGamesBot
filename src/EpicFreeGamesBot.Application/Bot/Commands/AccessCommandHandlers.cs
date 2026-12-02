using EpicFreeGamesBot.Application.Abstractions;
using EpicFreeGamesBot.Application.Giveaways;
using EpicFreeGamesBot.Application.Owner;
using EpicFreeGamesBot.Domain.SeedWork;
using EpicFreeGamesBot.Domain.Settings;
using EpicFreeGamesBot.Domain.Users;
using Mediator;
using Microsoft.Extensions.Logging;

namespace EpicFreeGamesBot.Application.Bot.Commands;

/// <summary>/start (DESIGN.md §3.2–3.3): новая заявка или ответ по статусу.</summary>
public sealed class StartCommandHandler(
    IUserRepository users,
    IBotSettingsRepository settingsRepository,
    IUnitOfWork unitOfWork,
    IBotMessenger messenger,
    TimeProvider time) : ICommandHandler<StartCommand>
{
    public async ValueTask<Unit> Handle(StartCommand command, CancellationToken cancellationToken)
    {
        var settings = await settingsRepository.GetAsync(cancellationToken);
        var user = await users.GetByTelegramIdAsync(command.From.Id, cancellationToken);

        string reply;
        var showKeyboard = false;

        if (user is null)
        {
            if (settings.MaintenanceMode)
            {
                reply = BotTexts.Maintenance;
            }
            else if (!settings.RegistrationOpen)
            {
                reply = BotTexts.RegistrationClosed;
            }
            else
            {
                // Событие UserRegistered после сохранения уведомит админов.
                users.Add(User.Register(command.From.Id, command.From.Name, command.From.Username, time.GetUtcNow().UtcDateTime));
                reply = BotTexts.PrivateBotPending;
            }
        }
        else
        {
            user.UpdateProfile(command.From.Name, command.From.Username);

            if (settings.MaintenanceMode && !user.IsAdmin)
            {
                reply = BotTexts.Maintenance;
            }
            else if (user.IsApproved)
            {
                // Повторный /start возвращает уведомления, если бот был заблокирован (DESIGN.md §4.6).
                user.EnableNotifications();
                reply = BotTexts.Welcome;
                showKeyboard = true;
            }
            else
            {
                reply = BotTexts.ForStatus(user.Status);
            }
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);
        await messenger.SendAsync(
            command.ChatId,
            new BotMessage(BotTexts.Html(reply), ShowMainKeyboard: showKeyboard),
            cancellationToken);
        return Unit.Value;
    }
}

/// <summary>/claim &lt;код&gt; (DESIGN.md §3.4). Без активного кода ведёт себя как неизвестная команда.</summary>
public sealed class ClaimOwnerCommandHandler(
    OwnerClaimCodeStore claimCodes,
    IUserRepository users,
    IBotSettingsRepository settingsRepository,
    IUnitOfWork unitOfWork,
    IBotMessenger messenger,
    GiveawayNotifier notifier,
    TimeProvider time,
    ILogger<ClaimOwnerCommandHandler> logger) : ICommandHandler<ClaimOwnerCommand>
{
    public async ValueTask<Unit> Handle(ClaimOwnerCommand command, CancellationToken cancellationToken)
    {
        if (claimCodes.IsActive && await users.OwnerExistsAsync(cancellationToken))
        {
            claimCodes.Invalidate();
        }

        var result = claimCodes.TryConsume(command.From.Id, command.Code);
        if (result is ClaimResult.NotActive or ClaimResult.TooManyAttempts)
        {
            await ReplyAsync(command.ChatId, BotTexts.Unknown, cancellationToken);
            return Unit.Value;
        }

        if (result == ClaimResult.InvalidCode)
        {
            logger.LogWarning("Invalid /claim attempt from Telegram user {TelegramId}", command.From.Id);
            await ReplyAsync(command.ChatId, BotTexts.ClaimInvalid, cancellationToken);
            return Unit.Value;
        }

        var now = time.GetUtcNow().UtcDateTime;
        var user = await users.GetByTelegramIdAsync(command.From.Id, cancellationToken);
        if (user is null)
        {
            user = User.Register(command.From.Id, command.From.Name, command.From.Username, now);
            users.Add(user);
        }
        else
        {
            user.UpdateProfile(command.From.Name, command.From.Username);
        }

        user.BecomeOwner(now);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        logger.LogWarning("Telegram user {TelegramId} became the owner", command.From.Id);

        await messenger.SendAsync(
            command.ChatId, new BotMessage(BotTexts.Html(BotTexts.OwnerClaimed), ShowMainKeyboard: true), cancellationToken);

        var settings = await settingsRepository.GetAsync(cancellationToken);
        await notifier.SendCurrentToNewUserAsync(user, settings, cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return Unit.Value;
    }

    private Task ReplyAsync(long chatId, string text, CancellationToken cancellationToken) =>
        messenger.SendAsync(chatId, new BotMessage(BotTexts.Html(text)), cancellationToken);
}

/// <summary>Пользователь заблокировал бота — выключаем ему уведомления, данные не трогаем (DESIGN.md §4.6).</summary>
public sealed class BotBlockedCommandHandler(IUserRepository users, IUnitOfWork unitOfWork)
    : ICommandHandler<BotBlockedCommand>
{
    public async ValueTask<Unit> Handle(BotBlockedCommand command, CancellationToken cancellationToken)
    {
        var user = await users.GetByTelegramIdAsync(command.TelegramId, cancellationToken);
        if (user is not null)
        {
            user.DisableNotifications();
            await unitOfWork.SaveChangesAsync(cancellationToken);
        }

        return Unit.Value;
    }
}

public sealed class NoopButtonCommandHandler(IBotMessenger messenger) : ICommandHandler<NoopButtonCommand>
{
    public async ValueTask<Unit> Handle(NoopButtonCommand command, CancellationToken cancellationToken)
    {
        await messenger.AnswerButtonAsync(command.CallbackQueryId, null, cancellationToken);
        return Unit.Value;
    }
}
