using EpicFreeGamesBot.Application.Abstractions;
using EpicFreeGamesBot.Application.Bot;
using EpicFreeGamesBot.Domain.Games;
using EpicFreeGamesBot.Domain.Giveaways;
using EpicFreeGamesBot.Domain.Settings;
using EpicFreeGamesBot.Domain.Users;
using Microsoft.Extensions.Logging;

namespace EpicFreeGamesBot.Application.Giveaways;

/// <summary>
/// Отправка раздач пользователям по правилам «кому что показывать» (DESIGN.md §5.3, §5.4).
/// Изменения (журнал доставок, отключение уведомлений) сохраняет вызывающий сценарий.
/// </summary>
public sealed class GiveawayNotifier(
    IBotMessenger messenger,
    IGiveawayDeliveryLog deliveries,
    IGiveawayRepository giveaways,
    IGameRepository games,
    TimeProvider time,
    ILogger<GiveawayNotifier> logger)
{
    /// <summary>
    /// Рассылка одной раздачи: только тем, у кого нет статуса на игру и кому она ещё не доставлялась.
    /// </summary>
    /// <returns>Сколько сообщений отправлено.</returns>
    public async Task<int> BroadcastAsync(
        Giveaway giveaway,
        Game game,
        IReadOnlyList<User> recipients,
        BotSettings settings,
        CancellationToken cancellationToken)
    {
        var sent = 0;
        foreach (var user in recipients)
        {
            if (await DeliverAsync(user, giveaway, game, settings, cancellationToken))
            {
                sent++;
            }
        }

        return sent;
    }

    /// <summary>Только что одобренному пользователю — все текущие раздачи без его статуса, с кнопками.</summary>
    public async Task SendCurrentToNewUserAsync(User user, BotSettings settings, CancellationToken cancellationToken)
    {
        foreach (var (giveaway, game) in await GetActiveAsync(cancellationToken))
        {
            await DeliverAsync(user, giveaway, game, settings, cancellationToken);
        }
    }

    /// <summary>
    /// /free: все текущие раздачи независимо от статусов; игры со статусом — без кнопок.
    /// </summary>
    /// <returns><c>false</c>, если активных раздач нет.</returns>
    public async Task<bool> SendAllCurrentAsync(User user, BotSettings settings, CancellationToken cancellationToken)
    {
        var active = await GetActiveAsync(cancellationToken);
        foreach (var (giveaway, game) in active)
        {
            var status = user.GetGameStatus(game.Id);
            var message = GiveawayMessageFormatter.Format(game, giveaway, settings, status, withButtons: status is null);
            await messenger.SendAsync(user.TelegramId, message, cancellationToken);
        }

        return active.Count > 0;
    }

    private async Task<bool> DeliverAsync(
        User user,
        Giveaway giveaway,
        Game game,
        BotSettings settings,
        CancellationToken cancellationToken)
    {
        if (!user.IsApproved
            || user.GetGameStatus(game.Id) is not null
            || await deliveries.ExistsAsync(giveaway.Id, user.Id, cancellationToken))
        {
            return false;
        }

        var message = GiveawayMessageFormatter.Format(game, giveaway, settings, status: null, withButtons: true);
        try
        {
            var messageId = await messenger.SendAsync(user.TelegramId, message, cancellationToken);
            deliveries.Add(giveaway.Id, user.Id, messageId, time.GetUtcNow().UtcDateTime);
            return true;
        }
        catch (RecipientUnavailableException)
        {
            logger.LogInformation("User {UserId} blocked the bot; notifications disabled", user.Id);
            user.DisableNotifications();
            return false;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError(ex, "Failed to deliver giveaway {GiveawayId} to user {UserId}", giveaway.Id, user.Id);
            return false;
        }
    }

    private async Task<IReadOnlyList<(Giveaway Giveaway, Game Game)>> GetActiveAsync(CancellationToken cancellationToken)
    {
        var result = new List<(Giveaway, Game)>();
        foreach (var giveaway in await giveaways.GetActiveAsync(time.GetUtcNow().UtcDateTime, cancellationToken))
        {
            var game = await games.GetByIdAsync(giveaway.GameId, cancellationToken);
            if (game is not null)
            {
                result.Add((giveaway, game));
            }
        }

        return result;
    }
}
