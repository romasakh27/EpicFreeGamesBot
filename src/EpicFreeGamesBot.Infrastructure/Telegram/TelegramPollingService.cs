using EpicFreeGamesBot.Application.Bot;
using EpicFreeGamesBot.Infrastructure.Persistence;
using Mediator;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Telegram.Bot;
using Telegram.Bot.Polling;
using Telegram.Bot.Types;
using Telegram.Bot.Types.Enums;

namespace EpicFreeGamesBot.Infrastructure.Telegram;

/// <summary>
/// Каждый апдейт обрабатывается в своём DI-scope через Mediator. Ошибка одного апдейта
/// логируется и не останавливает получение остальных.
/// </summary>
internal sealed class TelegramUpdateHandler(IServiceScopeFactory scopeFactory, ILogger<TelegramUpdateHandler> logger)
    : IUpdateHandler
{
    private static readonly TimeSpan PollingErrorDelay = TimeSpan.FromSeconds(5);

    public async Task HandleUpdateAsync(ITelegramBotClient botClient, Update update, CancellationToken cancellationToken)
    {
        var command = TelegramUpdateMapper.Map(update);
        if (command is null)
        {
            return;
        }

        try
        {
            await using var scope = scopeFactory.CreateAsyncScope();
            var sender = scope.ServiceProvider.GetRequiredService<ISender>();
            await sender.Send(command, cancellationToken);
        }
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
        {
            logger.LogError(ex, "Failed to handle update {UpdateId} ({Command})", update.Id, command.GetType().Name);
        }
    }

    public async Task HandleErrorAsync(
        ITelegramBotClient botClient,
        Exception exception,
        HandleErrorSource source,
        CancellationToken cancellationToken)
    {
        logger.LogWarning(exception, "Telegram {Source} error", source);
        if (source == HandleErrorSource.PollingError)
        {
            // Нет сети или Telegram недоступен — не крутим запросы в цикле.
            await Task.Delay(PollingErrorDelay, cancellationToken);
        }
    }
}

/// <summary>
/// Получение апдейтов long polling'ом (DESIGN.md §7.2): только исходящие соединения, белый IP не нужен.
/// Работает в одном экземпляре — второй получатель вызвал бы конфликт у Telegram.
/// </summary>
internal sealed class TelegramPollingService(
    ITelegramBotClient bot,
    TelegramUpdateHandler handler,
    DatabaseReadiness readiness,
    IOptions<MiniAppOptions> miniApp,
    ILogger<TelegramPollingService> logger) : BackgroundService
{
    private static readonly TimeSpan RestartDelay = TimeSpan.FromSeconds(10);

    private static readonly ReceiverOptions Options = new()
    {
        AllowedUpdates = [UpdateType.Message, UpdateType.CallbackQuery, UpdateType.MyChatMember],
    };

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await readiness.WaitAsync(stoppingToken);

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                // Прототип работал через webhook: при активном webhook getUpdates недоступен.
                await bot.DeleteWebhook(dropPendingUpdates: false, cancellationToken: stoppingToken);
                var me = await bot.GetMe(stoppingToken);
                logger.LogInformation("Telegram bot @{Username} started (long polling)", me.Username);

                await SetMenuButtonAsync(stoppingToken);
                await bot.ReceiveAsync(handler, Options, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Telegram polling stopped, restarting in {Delay}", RestartDelay);
                await Task.Delay(RestartDelay, stoppingToken);
            }
        }
    }

    /// <summary>
    /// Кнопка меню бота открывает Mini App (DESIGN.md §4.1). Ставится для всех чатов при каждом старте,
    /// поэтому адрес из конфигурации — источник правды. Без адреса меню не трогаем.
    /// Ошибка здесь не мешает боту работать.
    /// </summary>
    private async Task SetMenuButtonAsync(CancellationToken cancellationToken)
    {
        var url = miniApp.Value.GetUri();
        if (url is null)
        {
            logger.LogWarning("MiniApp:Url is not configured (or is not an https URL): the menu button is not set");
            return;
        }

        try
        {
            await bot.SetChatMenuButton(
                menuButton: new MenuButtonWebApp { Text = BotTexts.MiniAppButton, WebApp = new WebAppInfo { Url = url.ToString() } },
                cancellationToken: cancellationToken);
            logger.LogInformation("Mini App menu button set to {Url}", url);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "Failed to set the Mini App menu button");
        }
    }
}
