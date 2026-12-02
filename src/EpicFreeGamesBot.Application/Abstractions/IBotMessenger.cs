namespace EpicFreeGamesBot.Application.Abstractions;

/// <summary>Кнопка под сообщением. <paramref name="CallbackData"/> — не длиннее 64 байт (лимит Telegram).</summary>
public sealed record InlineButton(string Text, string CallbackData);

/// <summary>
/// Исходящее сообщение. <see cref="Html"/> — текст в HTML-разметке Telegram (пользовательские данные экранированы).
/// Если задан <see cref="PhotoUrl"/>, сообщение отправляется как фото с подписью.
/// <see cref="ShowMainKeyboard"/> — показать постоянную кнопку «Что сейчас бесплатно» под полем ввода.
/// </summary>
public sealed record BotMessage(
    string Html,
    IReadOnlyList<IReadOnlyList<InlineButton>>? Buttons = null,
    string? PhotoUrl = null,
    bool ShowMainKeyboard = false);

/// <summary>Отправка сообщений пользователям. Реализация — Telegram (Infrastructure).</summary>
public interface IBotMessenger
{
    /// <returns>Идентификатор отправленного сообщения.</returns>
    /// <exception cref="RecipientUnavailableException">Пользователь заблокировал бота или чат недоступен.</exception>
    Task<int> SendAsync(long chatId, BotMessage message, CancellationToken cancellationToken);

    /// <summary>Заменить кнопки у отправленного сообщения (<c>null</c> — убрать).</summary>
    Task EditButtonsAsync(
        long chatId,
        int messageId,
        IReadOnlyList<IReadOnlyList<InlineButton>>? buttons,
        CancellationToken cancellationToken);

    /// <summary>Ответ на нажатие кнопки: убирает «часики» у кнопки, можно показать короткий текст.</summary>
    Task AnswerButtonAsync(string callbackQueryId, string? text, CancellationToken cancellationToken);
}

/// <summary>Сообщение не доставить: бот заблокирован пользователем или чат удалён (HTTP 403 у Telegram).</summary>
public sealed class RecipientUnavailableException(long chatId, Exception? inner = null)
    : Exception($"Chat {chatId} is unavailable for the bot.", inner)
{
    public long ChatId { get; } = chatId;
}
