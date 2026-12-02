using EpicFreeGamesBot.Application.Abstractions;
using EpicFreeGamesBot.Domain.Users;

namespace EpicFreeGamesBot.Application.Bot;

/// <summary>Наборы кнопок под сообщениями (DESIGN.md §4.2, §3.3).</summary>
public static class Keyboards
{
    /// <summary>
    /// Кнопки под раздачей: без статуса — «В коллекцию» и «Игнорировать»;
    /// со статусом — подпись статуса и «Отменить».
    /// </summary>
    public static IReadOnlyList<IReadOnlyList<InlineButton>> ForGame(Guid gameId, UserGameStatus? status) =>
        status switch
        {
            null =>
            [
                [
                    new InlineButton("➕ В коллекцию", CallbackData.Build(ButtonAction.AddToCollection, gameId)),
                    new InlineButton("🚫 Игнорировать", CallbackData.Build(ButtonAction.Ignore, gameId)),
                ],
            ],
            _ =>
            [
                [
                    new InlineButton(StatusLabel(status.Value), CallbackData.Noop),
                    new InlineButton("↩️ Отменить", CallbackData.Build(ButtonAction.ClearStatus, gameId)),
                ],
            ],
        };

    public static IReadOnlyList<IReadOnlyList<InlineButton>> ForModeration(Guid userId) =>
    [
        [
            new InlineButton("✅ Одобрить", CallbackData.Build(ButtonAction.Approve, userId)),
            new InlineButton("❌ Отклонить", CallbackData.Build(ButtonAction.Reject, userId)),
        ],
    ];

    /// <summary>Одна кнопка-подпись без действия (например, «✅ Одобрил @admin»).</summary>
    public static IReadOnlyList<IReadOnlyList<InlineButton>> Label(string text) =>
        [[new InlineButton(text, CallbackData.Noop)]];

    public static string StatusLabel(UserGameStatus status) =>
        status == UserGameStatus.Collection ? BotTexts.InCollectionLabel : BotTexts.IgnoredLabel;
}
