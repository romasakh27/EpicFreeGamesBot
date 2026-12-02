using Mediator;

namespace EpicFreeGamesBot.Application.Bot.Commands;

/// <summary>Отправитель апдейта в Telegram.</summary>
public sealed record TelegramUserInfo(long Id, string Name, string? Username);

/// <summary>
/// Команда, доступная только одобренным пользователям. Проверку делает <see cref="AccessGateBehavior{TMessage,TResponse}"/>;
/// обработчик получает пользователя и настройки из <see cref="CurrentUserContext"/>.
/// </summary>
public interface IGatedCommand : ICommand
{
    TelegramUserInfo From { get; }

    long ChatId { get; }

    /// <summary>Для нажатий кнопок — id callback-запроса (ответ уходит через него), иначе <c>null</c>.</summary>
    string? CallbackQueryId { get; }
}

/// <summary>/start — регистрация или ответ по статусу (DESIGN.md §3.2, §4.1).</summary>
public sealed record StartCommand(TelegramUserInfo From, long ChatId) : ICommand;

/// <summary>/claim &lt;код&gt; — холодный старт (DESIGN.md §3.4).</summary>
public sealed record ClaimOwnerCommand(TelegramUserInfo From, long ChatId, string? Code) : ICommand;

/// <summary>Пользователь заблокировал бота (апдейт my_chat_member).</summary>
public sealed record BotBlockedCommand(long TelegramId) : ICommand;

/// <summary>Нажатие кнопки-подписи без действия.</summary>
public sealed record NoopButtonCommand(string CallbackQueryId) : ICommand;

public sealed record HelpCommand(TelegramUserInfo From, long ChatId) : IGatedCommand
{
    public string? CallbackQueryId => null;
}

/// <summary>/free и кнопка «Что сейчас бесплатно».</summary>
public sealed record ShowFreeGamesCommand(TelegramUserInfo From, long ChatId) : IGatedCommand
{
    public string? CallbackQueryId => null;
}

public sealed record UnknownMessageCommand(TelegramUserInfo From, long ChatId) : IGatedCommand
{
    public string? CallbackQueryId => null;
}

/// <summary>Кнопки под раздачей: в коллекцию / игнорировать / отменить.</summary>
public sealed record GameButtonCommand(
    TelegramUserInfo From,
    long ChatId,
    int MessageId,
    string CallbackQueryId,
    ButtonAction Action,
    Guid GameId) : IGatedCommand
{
    string? IGatedCommand.CallbackQueryId => CallbackQueryId;
}

/// <summary>Кнопки под заявкой: одобрить / отклонить (только Admin и Owner).</summary>
public sealed record ModerationButtonCommand(
    TelegramUserInfo From,
    long ChatId,
    int MessageId,
    string CallbackQueryId,
    bool Approve,
    Guid UserId) : IGatedCommand
{
    string? IGatedCommand.CallbackQueryId => CallbackQueryId;
}
