using EpicFreeGamesBot.Application.Abstractions;
using EpicFreeGamesBot.Application.Giveaways;
using EpicFreeGamesBot.Domain.Games;
using EpicFreeGamesBot.Domain.Users;
using Mediator;

namespace EpicFreeGamesBot.Application.Bot.Commands;

// Обработчики ниже вызываются только для одобренных пользователей (AccessGateBehavior),
// изменения сохраняет он же после обработчика.

public sealed class HelpCommandHandler(IBotMessenger messenger) : ICommandHandler<HelpCommand>
{
    public async ValueTask<Unit> Handle(HelpCommand command, CancellationToken cancellationToken)
    {
        await messenger.SendAsync(command.ChatId, new BotMessage(BotTexts.Help, ShowMainKeyboard: true), cancellationToken);
        return Unit.Value;
    }
}

public sealed class UnknownMessageCommandHandler(IBotMessenger messenger) : ICommandHandler<UnknownMessageCommand>
{
    public async ValueTask<Unit> Handle(UnknownMessageCommand command, CancellationToken cancellationToken)
    {
        await messenger.SendAsync(command.ChatId, new BotMessage(BotTexts.Html(BotTexts.Unknown)), cancellationToken);
        return Unit.Value;
    }
}

/// <summary>/free (DESIGN.md §5.3): все текущие раздачи; игры со статусом — без кнопок.</summary>
public sealed class ShowFreeGamesCommandHandler(
    CurrentUserContext context,
    GiveawayNotifier notifier,
    IBotMessenger messenger) : ICommandHandler<ShowFreeGamesCommand>
{
    public async ValueTask<Unit> Handle(ShowFreeGamesCommand command, CancellationToken cancellationToken)
    {
        if (!await notifier.SendAllCurrentAsync(context.User, context.Settings, cancellationToken))
        {
            await messenger.SendAsync(command.ChatId, new BotMessage(BotTexts.Html(BotTexts.NoGiveaways)), cancellationToken);
        }

        return Unit.Value;
    }
}

/// <summary>
/// Кнопки под раздачей (DESIGN.md §5.5): меняют статус игры у пользователя и перерисовывают кнопки
/// именно этого сообщения. Повторное нажатие устаревшей кнопки безопасно.
/// </summary>
public sealed class GameButtonCommandHandler(
    CurrentUserContext context,
    IGameRepository games,
    IBotMessenger messenger,
    TimeProvider time) : ICommandHandler<GameButtonCommand>
{
    public async ValueTask<Unit> Handle(GameButtonCommand command, CancellationToken cancellationToken)
    {
        var game = await games.GetByIdAsync(command.GameId, cancellationToken);
        if (game is null)
        {
            await messenger.AnswerButtonAsync(command.CallbackQueryId, BotTexts.GameNotFound, cancellationToken);
            return Unit.Value;
        }

        var user = context.User;
        var now = time.GetUtcNow().UtcDateTime;
        string answer;

        switch (command.Action)
        {
            case ButtonAction.AddToCollection:
                user.SetGameStatus(game.Id, UserGameStatus.Collection, GameSource.Giveaway, now);
                answer = BotTexts.AddedToCollection;
                break;
            case ButtonAction.Ignore:
                user.SetGameStatus(game.Id, UserGameStatus.Ignored, GameSource.Giveaway, now);
                answer = BotTexts.IgnoredGame;
                break;
            case ButtonAction.ClearStatus:
                user.ClearGameStatus(game.Id);
                answer = BotTexts.StatusCleared;
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(command), command.Action, "Not a game action.");
        }

        await messenger.EditButtonsAsync(
            command.ChatId, command.MessageId, Keyboards.ForGame(game.Id, user.GetGameStatus(game.Id)), cancellationToken);
        await messenger.AnswerButtonAsync(command.CallbackQueryId, answer, cancellationToken);
        return Unit.Value;
    }
}

/// <summary>Одобрение и отклонение заявки из чата (DESIGN.md §3.3). Только Admin и Owner.</summary>
public sealed class ModerationButtonCommandHandler(
    CurrentUserContext context,
    IUserRepository users,
    IBotMessenger messenger,
    TimeProvider time) : ICommandHandler<ModerationButtonCommand>
{
    public async ValueTask<Unit> Handle(ModerationButtonCommand command, CancellationToken cancellationToken)
    {
        var admin = context.User;
        if (!admin.IsAdmin)
        {
            await messenger.AnswerButtonAsync(command.CallbackQueryId, BotTexts.NotEnoughRights, cancellationToken);
            return Unit.Value;
        }

        var target = await users.GetByIdAsync(command.UserId, cancellationToken);
        if (target is null)
        {
            await messenger.AnswerButtonAsync(command.CallbackQueryId, BotTexts.UserNotFound, cancellationToken);
            return Unit.Value;
        }

        var now = time.GetUtcNow().UtcDateTime;
        var changed = command.Approve ? target.Approve(now) : target.Reject(now);
        if (!changed)
        {
            await messenger.AnswerButtonAsync(
                command.CallbackQueryId, BotTexts.AlreadyProcessed(target.Status), cancellationToken);
            return Unit.Value;
        }

        // Уведомление пользователю отправят обработчики событий UserApproved / UserRejected после сохранения.
        await messenger.EditButtonsAsync(
            command.ChatId,
            command.MessageId,
            Keyboards.Label(BotTexts.ModerationDone(command.Approve, admin)),
            cancellationToken);
        await messenger.AnswerButtonAsync(command.CallbackQueryId, null, cancellationToken);
        return Unit.Value;
    }
}
