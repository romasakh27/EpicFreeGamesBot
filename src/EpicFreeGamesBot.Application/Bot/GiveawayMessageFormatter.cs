using System.Text;
using EpicFreeGamesBot.Application.Abstractions;
using EpicFreeGamesBot.Domain.Games;
using EpicFreeGamesBot.Domain.Giveaways;
using EpicFreeGamesBot.Domain.Settings;
using EpicFreeGamesBot.Domain.Users;

namespace EpicFreeGamesBot.Application.Bot;

/// <summary>
/// Сообщение о раздаче (DESIGN.md §4.2): постер, название, «бесплатно до» по часовому поясу из настроек,
/// ссылка на страницу в магазине.
/// </summary>
public static class GiveawayMessageFormatter
{
    /// <param name="status">Статус игры у получателя (или <c>null</c>).</param>
    /// <param name="withButtons">
    /// <c>true</c> — кнопки по статусу; <c>false</c> — без кнопок, статус строкой (так /free показывает игры со статусом).
    /// </param>
    public static BotMessage Format(
        Game game,
        Giveaway giveaway,
        BotSettings settings,
        UserGameStatus? status,
        bool withButtons)
    {
        var text = new StringBuilder()
            .Append("🎁 <b>").Append(BotTexts.Html(game.Title)).Append("</b>\n")
            .Append("Бесплатно до <b>")
            .Append(DisplayTime.Format(giveaway.EndsAt, settings.TimeZoneId))
            .Append("</b> (").Append(BotTexts.Html(DisplayTime.ZoneLabel(settings.TimeZoneId))).Append(')');

        var storeUrl = StoreUrl(game, settings.EpicLocale);
        if (storeUrl is not null)
        {
            text.Append("\n<a href=\"").Append(BotTexts.Html(storeUrl)).Append("\">Открыть в Epic Games Store</a>");
        }

        if (!withButtons && status is not null)
        {
            text.Append("\n\n").Append(Keyboards.StatusLabel(status.Value));
        }

        return new BotMessage(
            text.ToString(),
            withButtons ? Keyboards.ForGame(game.Id, status) : null,
            game.ImageUrl);
    }

    public static string? StoreUrl(Game game, string locale) => StoreUrl(game.PageSlug, locale);

    public static string? StoreUrl(string? pageSlug, string locale) =>
        string.IsNullOrWhiteSpace(pageSlug)
            ? null
            : $"https://store.epicgames.com/{Uri.EscapeDataString(locale)}/p/{Uri.EscapeDataString(pageSlug)}";
}
