using EpicFreeGamesBot.Application.Abstractions;
using EpicFreeGamesBot.Application.Bot;
using EpicFreeGamesBot.Domain.Games;
using EpicFreeGamesBot.Domain.Giveaways;
using EpicFreeGamesBot.Domain.SeedWork;
using EpicFreeGamesBot.Domain.Settings;
using EpicFreeGamesBot.Domain.Users;
using Microsoft.Extensions.Logging;

namespace EpicFreeGamesBot.Application.Giveaways;

/// <summary>Итог проверки Epic.</summary>
public sealed record EpicCheckResult(bool Success, int GiveawaysFound, int NewGiveaways, int MessagesSent, string? Error);

/// <summary>
/// Проверка Epic (DESIGN.md §5.1): найти текущие раздачи, обновить справочник игр и раздач,
/// разослать новые, записать результат, при серии сбоев — предупредить админов.
/// Ошибки не выбрасывает: следующая попытка — по расписанию.
/// </summary>
public sealed class EpicCheckService(
    IEpicGamesClient epic,
    IBotSettingsRepository settingsRepository,
    IGameRepository games,
    IGiveawayRepository giveaways,
    IUserRepository users,
    IEpicCheckLog checkLog,
    IUnitOfWork unitOfWork,
    GiveawayNotifier notifier,
    AdminNotifier adminNotifier,
    TimeProvider time,
    ILogger<EpicCheckService> logger)
{
    /// <summary>На какой ошибке подряд предупреждать админов.</summary>
    public const int AlertAfterFailures = 3;

    public async Task<EpicCheckResult> RunAsync(CancellationToken cancellationToken)
    {
        var startedAt = Now;
        var previousFailures = await checkLog.GetConsecutiveFailuresAsync(cancellationToken);
        var settings = await settingsRepository.GetAsync(cancellationToken);

        EpicCheckResult result;
        try
        {
            result = await CheckAsync(settings, cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            logger.LogError(ex, "Epic check failed");
            result = new EpicCheckResult(false, 0, 0, 0, $"{ex.GetType().Name}: {ex.Message}");
        }

        checkLog.Add(new EpicCheckRunRecord(
            startedAt, Now, result.Success, result.GiveawaysFound, result.NewGiveaways, result.Error));
        await unitOfWork.SaveChangesAsync(cancellationToken);

        await AlertAdminsIfNeededAsync(result, previousFailures, settings, cancellationToken);

        logger.LogInformation(
            "Epic check finished: success={Success}, found={Found}, new={New}, sent={Sent}",
            result.Success, result.GiveawaysFound, result.NewGiveaways, result.MessagesSent);
        return result;
    }

    private async Task<EpicCheckResult> CheckAsync(BotSettings settings, CancellationToken cancellationToken)
    {
        var offers = await epic.GetCurrentGiveawaysAsync(settings.EpicCountry, settings.EpicLocale, cancellationToken);

        // Первый запуск на пустой базе: запоминаем текущие раздачи без рассылки (DESIGN.md §5.4).
        var isFirstRun = !await giveaways.AnyAsync(cancellationToken);
        var detected = new List<(Giveaway Giveaway, Game Game)>();

        foreach (var offer in offers)
        {
            var game = await FindOrCreateGameAsync(offer.Game, cancellationToken);

            var giveaway = await giveaways.FindAsync(game.Id, offer.StartsAt, cancellationToken);
            if (giveaway is null)
            {
                giveaway = Giveaway.Detect(game.Id, offer.StartsAt, offer.EndsAt, Now);
                giveaways.Add(giveaway);
                detected.Add((giveaway, game));
            }
            else
            {
                giveaway.UpdateEnd(offer.EndsAt);
                if (!giveaway.IsNotified)
                {
                    // Найдена раньше, но рассылка не завершилась (например, процесс упал) — доделываем.
                    detected.Add((giveaway, game));
                }
            }
        }

        if (isFirstRun)
        {
            foreach (var (giveaway, _) in detected)
            {
                giveaway.MarkNotified(Now);
            }

            await unitOfWork.SaveChangesAsync(cancellationToken);
            logger.LogInformation("First Epic check: {Count} giveaway(s) remembered without notifications", detected.Count);
            return new EpicCheckResult(true, offers.Count, detected.Count, 0, null);
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);

        var sent = 0;
        if (detected.Count > 0)
        {
            var recipients = await users.GetNotificationRecipientsAsync(cancellationToken);
            foreach (var (giveaway, game) in detected)
            {
                sent += await notifier.BroadcastAsync(giveaway, game, recipients, settings, cancellationToken);
                giveaway.MarkNotified(Now);
                await unitOfWork.SaveChangesAsync(cancellationToken);
            }
        }

        return new EpicCheckResult(true, offers.Count, detected.Count, sent, null);
    }

    /// <summary>Сопоставление: Epic-id, затем нормализованное название (DESIGN.md §5.2).</summary>
    private async Task<Game> FindOrCreateGameAsync(EpicGameData data, CancellationToken cancellationToken)
    {
        var game = await games.FindByEpicIdAsync(data.Namespace, data.Id, cancellationToken);
        if (game is null)
        {
            var byTitle = await games.FindByNormalizedTitleAsync(TitleNormalizer.Normalize(data.Title), cancellationToken);
            game = byTitle is { HasEpicId: false } ? byTitle : null;
        }

        if (game is null)
        {
            game = Game.FromEpic(data, Now);
            games.Add(game);
        }
        else
        {
            game.ApplyEpicData(data);
        }

        return game;
    }

    private async Task AlertAdminsIfNeededAsync(
        EpicCheckResult result,
        int previousFailures,
        BotSettings settings,
        CancellationToken cancellationToken)
    {
        if (!result.Success && previousFailures + 1 == AlertAfterFailures)
        {
            var since = DisplayTime.Format(Now, settings.TimeZoneId);
            await adminNotifier.NotifyAsync(
                new BotMessage(BotTexts.EpicUnavailable(since, result.Error ?? "unknown")), cancellationToken);
        }
        else if (result.Success && previousFailures >= AlertAfterFailures)
        {
            await adminNotifier.NotifyAsync(new BotMessage(BotTexts.EpicRecovered), cancellationToken);
        }
    }

    private DateTime Now => time.GetUtcNow().UtcDateTime;
}
