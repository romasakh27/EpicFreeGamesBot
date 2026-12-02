using EpicFreeGamesBot.Application.Bot;
using EpicFreeGamesBot.Application.Bot.Commands;
using Mediator;
using Telegram.Bot.Types;
using Telegram.Bot.Types.Enums;

namespace EpicFreeGamesBot.Infrastructure.Telegram;

/// <summary>
/// Апдейт Telegram → команда приложения (DESIGN.md §7.2). Обрабатываются только личные чаты;
/// остальные типы апдейтов игнорируются (<c>null</c>).
/// </summary>
internal static class TelegramUpdateMapper
{
    public static ICommand? Map(Update update) => update switch
    {
        { Message: { } message } => MapMessage(message),
        { CallbackQuery: { } callback } => MapCallback(callback),
        { MyChatMember: { } member } => MapChatMember(member),
        _ => null,
    };

    private static ICommand? MapMessage(Message message)
    {
        if (message.Chat.Type != ChatType.Private || message.From is not { IsBot: false } from || message.Text is null)
        {
            return null;
        }

        var user = ToUserInfo(from);
        var chatId = message.Chat.Id;
        var text = message.Text.Trim();

        if (text == BotTexts.FreeGamesButton)
        {
            return new ShowFreeGamesCommand(user, chatId);
        }

        var (command, argument) = SplitCommand(text);
        return command switch
        {
            "/start" => new StartCommand(user, chatId),
            "/help" => new HelpCommand(user, chatId),
            "/free" => new ShowFreeGamesCommand(user, chatId),
            "/claim" => new ClaimOwnerCommand(user, chatId, argument),
            _ => new UnknownMessageCommand(user, chatId),
        };
    }

    private static ICommand? MapCallback(CallbackQuery callback)
    {
        if (callback.Message is not { } message || message.Chat.Type != ChatType.Private)
        {
            return new NoopButtonCommand(callback.Id);
        }

        if (!CallbackData.TryParse(callback.Data, out var action, out var id) || action == ButtonAction.Noop)
        {
            return new NoopButtonCommand(callback.Id);
        }

        var user = ToUserInfo(callback.From);
        var chatId = message.Chat.Id;

        if (CallbackData.IsGameAction(action))
        {
            return new GameButtonCommand(user, chatId, message.Id, callback.Id, action, id);
        }

        return new ModerationButtonCommand(user, chatId, message.Id, callback.Id, action == ButtonAction.Approve, id);
    }

    private static ICommand? MapChatMember(ChatMemberUpdated member) =>
        member.Chat.Type == ChatType.Private && member.NewChatMember.Status == ChatMemberStatus.Kicked
            ? new BotBlockedCommand(member.From.Id)
            : null;

    /// <summary>«/claim@MyBot ABC» → («/claim», «ABC»).</summary>
    internal static (string Command, string? Argument) SplitCommand(string text)
    {
        if (!text.StartsWith('/'))
        {
            return (string.Empty, null);
        }

        var space = text.IndexOfAny([' ', '\n', '\t']);
        var head = space < 0 ? text : text[..space];
        var argument = space < 0 ? null : text[(space + 1)..].Trim();

        var mention = head.IndexOf('@');
        var command = (mention < 0 ? head : head[..mention]).ToLowerInvariant();
        return (command, string.IsNullOrEmpty(argument) ? null : argument);
    }

    private static TelegramUserInfo ToUserInfo(global::Telegram.Bot.Types.User from)
    {
        var name = string.Join(' ', new[] { from.FirstName, from.LastName }.Where(part => !string.IsNullOrWhiteSpace(part)));
        return new TelegramUserInfo(from.Id, name, from.Username);
    }
}
