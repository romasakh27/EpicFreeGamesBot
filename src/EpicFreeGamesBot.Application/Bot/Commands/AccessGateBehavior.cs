using EpicFreeGamesBot.Application.Abstractions;
using EpicFreeGamesBot.Domain.SeedWork;
using EpicFreeGamesBot.Domain.Settings;
using EpicFreeGamesBot.Domain.Users;
using Mediator;

namespace EpicFreeGamesBot.Application.Bot.Commands;

/// <summary>Пользователь и настройки текущего апдейта (scoped: один экземпляр на апдейт).</summary>
public sealed class CurrentUserContext
{
    private User? _user;
    private BotSettings? _settings;

    public User User => _user ?? throw new InvalidOperationException("Current user is not resolved.");

    public BotSettings Settings => _settings ?? throw new InvalidOperationException("Settings are not resolved.");

    internal void Set(User user, BotSettings settings)
    {
        _user = user;
        _settings = settings;
    }
}

/// <summary>
/// Общая проверка для <see cref="IGatedCommand"/>: обновить имя пользователя, режим обслуживания
/// (DESIGN.md §4.1), доступ только для одобренных (DESIGN.md §3.2). Иначе — ответ по статусу заявки.
/// </summary>
public sealed class AccessGateBehavior<TMessage, TResponse>(
    CurrentUserContext context,
    IUserRepository users,
    IBotSettingsRepository settingsRepository,
    IUnitOfWork unitOfWork,
    IBotMessenger messenger) : IPipelineBehavior<TMessage, TResponse>
    where TMessage : IGatedCommand
{
    public async ValueTask<TResponse> Handle(
        TMessage message,
        MessageHandlerDelegate<TMessage, TResponse> next,
        CancellationToken cancellationToken)
    {
        var user = await users.GetByTelegramIdAsync(message.From.Id, cancellationToken);
        user?.UpdateProfile(message.From.Name, message.From.Username);

        var settings = await settingsRepository.GetAsync(cancellationToken);

        string? denial = null;
        if (settings.MaintenanceMode && user?.IsAdmin != true)
        {
            denial = BotTexts.Maintenance;
        }
        else if (user is null)
        {
            denial = BotTexts.PrivateBotPending;
        }
        else if (!user.IsApproved)
        {
            denial = BotTexts.ForStatus(user.Status);
        }

        if (denial is not null)
        {
            await unitOfWork.SaveChangesAsync(cancellationToken);
            await ReplyAsync(message, denial, cancellationToken);
            return default!;
        }

        context.Set(user!, settings);
        var response = await next(message, cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return response;
    }

    private Task ReplyAsync(TMessage message, string text, CancellationToken cancellationToken) =>
        message.CallbackQueryId is { } callbackQueryId
            ? messenger.AnswerButtonAsync(callbackQueryId, text, cancellationToken)
            : messenger.SendAsync(message.ChatId, new BotMessage(BotTexts.Html(text)), cancellationToken);
}
