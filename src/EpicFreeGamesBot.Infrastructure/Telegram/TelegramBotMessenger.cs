using System.Net;
using EpicFreeGamesBot.Application.Abstractions;
using EpicFreeGamesBot.Application.Bot;
using Microsoft.Extensions.Logging;
using Telegram.Bot;
using Telegram.Bot.Exceptions;
using Telegram.Bot.Types;
using Telegram.Bot.Types.Enums;
using Telegram.Bot.Types.ReplyMarkups;

namespace EpicFreeGamesBot.Infrastructure.Telegram;

/// <summary>Отправка сообщений через Telegram Bot API.</summary>
internal sealed class TelegramBotMessenger(ITelegramBotClient bot, ILogger<TelegramBotMessenger> logger) : IBotMessenger
{
    private static readonly ReplyKeyboardMarkup MainKeyboard = new([[new KeyboardButton(BotTexts.FreeGamesButton)]])
    {
        ResizeKeyboard = true,
        IsPersistent = true,
    };

    private static readonly LinkPreviewOptions NoPreview = new() { IsDisabled = true };

    public async Task<int> SendAsync(long chatId, BotMessage message, CancellationToken cancellationToken)
    {
        var markup = BuildMarkup(message);
        try
        {
            if (message.PhotoUrl is not null)
            {
                try
                {
                    var photo = await bot.SendPhoto(
                        chatId,
                        InputFile.FromUri(message.PhotoUrl),
                        caption: message.Html,
                        parseMode: ParseMode.Html,
                        replyMarkup: markup,
                        cancellationToken: cancellationToken);
                    return photo.Id;
                }
                catch (ApiRequestException ex) when (ex.ErrorCode == (int)HttpStatusCode.BadRequest)
                {
                    // Telegram не смог скачать постер — отправим текстом.
                    logger.LogWarning(ex, "Failed to send photo to chat {ChatId}, falling back to text", chatId);
                }
            }

            var sent = await bot.SendMessage(
                chatId,
                message.Html,
                parseMode: ParseMode.Html,
                replyMarkup: markup,
                linkPreviewOptions: NoPreview,
                cancellationToken: cancellationToken);
            return sent.Id;
        }
        catch (ApiRequestException ex) when (ex.ErrorCode == (int)HttpStatusCode.Forbidden)
        {
            throw new RecipientUnavailableException(chatId, ex);
        }
    }

    public async Task EditButtonsAsync(
        long chatId,
        int messageId,
        IReadOnlyList<IReadOnlyList<InlineButton>>? buttons,
        CancellationToken cancellationToken)
    {
        try
        {
            await bot.EditMessageReplyMarkup(
                chatId,
                messageId,
                buttons is null ? null : ToInlineMarkup(buttons),
                cancellationToken: cancellationToken);
        }
        catch (ApiRequestException ex) when (ex.ErrorCode == (int)HttpStatusCode.BadRequest)
        {
            // Например, «message is not modified» при повторном нажатии — не ошибка.
            logger.LogDebug(ex, "Buttons of message {MessageId} in chat {ChatId} were not edited", messageId, chatId);
        }
    }

    public async Task AnswerButtonAsync(string callbackQueryId, string? text, CancellationToken cancellationToken)
    {
        try
        {
            await bot.AnswerCallbackQuery(callbackQueryId, text, cancellationToken: cancellationToken);
        }
        catch (ApiRequestException ex) when (ex.ErrorCode == (int)HttpStatusCode.BadRequest)
        {
            // Слишком старый callback (больше ~15 минут) — ответить уже нельзя, и это не важно.
            logger.LogDebug(ex, "Callback query {CallbackQueryId} was not answered", callbackQueryId);
        }
    }

    public async Task SendDocumentAsync(long chatId, BotDocument document, CancellationToken cancellationToken)
    {
        try
        {
            await using var content = new MemoryStream(document.Content, writable: false);
            await bot.SendDocument(
                chatId,
                InputFile.FromStream(content, document.FileName),
                caption: document.CaptionHtml,
                parseMode: ParseMode.Html,
                cancellationToken: cancellationToken);
        }
        catch (ApiRequestException ex) when (ex.ErrorCode == (int)HttpStatusCode.Forbidden)
        {
            throw new RecipientUnavailableException(chatId, ex);
        }
    }

    private static ReplyMarkup? BuildMarkup(BotMessage message) =>
        message.Buttons is { Count: > 0 } buttons ? ToInlineMarkup(buttons)
        : message.ShowMainKeyboard ? MainKeyboard
        : null;

    private static InlineKeyboardMarkup ToInlineMarkup(IReadOnlyList<IReadOnlyList<InlineButton>> buttons) =>
        new(buttons.Select(row => row.Select(button => InlineKeyboardButton.WithCallbackData(button.Text, button.CallbackData))));
}

/// <summary>Заглушка, когда токен бота не задан: сообщения не отправляются, только логируются.</summary>
internal sealed class DisabledBotMessenger(ILogger<DisabledBotMessenger> logger) : IBotMessenger
{
    public Task<int> SendAsync(long chatId, BotMessage message, CancellationToken cancellationToken)
    {
        logger.LogDebug("Telegram is not configured; message to chat {ChatId} was not sent", chatId);
        return Task.FromResult(0);
    }

    public Task EditButtonsAsync(
        long chatId,
        int messageId,
        IReadOnlyList<IReadOnlyList<InlineButton>>? buttons,
        CancellationToken cancellationToken) => Task.CompletedTask;

    public Task AnswerButtonAsync(string callbackQueryId, string? text, CancellationToken cancellationToken) =>
        Task.CompletedTask;

    public Task SendDocumentAsync(long chatId, BotDocument document, CancellationToken cancellationToken)
    {
        logger.LogDebug("Telegram is not configured; file {FileName} to chat {ChatId} was not sent", document.FileName, chatId);
        return Task.CompletedTask;
    }
}
