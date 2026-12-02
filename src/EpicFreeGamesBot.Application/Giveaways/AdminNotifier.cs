using EpicFreeGamesBot.Application.Abstractions;
using EpicFreeGamesBot.Domain.Users;
using Microsoft.Extensions.Logging;

namespace EpicFreeGamesBot.Application.Giveaways;

/// <summary>Сообщения всем Admin и Owner: заявки, алерты о сбоях Epic.</summary>
public sealed class AdminNotifier(IUserRepository users, IBotMessenger messenger, ILogger<AdminNotifier> logger)
{
    public async Task NotifyAsync(BotMessage message, CancellationToken cancellationToken)
    {
        foreach (var admin in await users.GetAdminsAsync(cancellationToken))
        {
            try
            {
                await messenger.SendAsync(admin.TelegramId, message, cancellationToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogWarning(ex, "Failed to notify admin {UserId}", admin.Id);
            }
        }
    }
}
