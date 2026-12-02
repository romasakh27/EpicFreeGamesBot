using EpicFreeGamesBot.Application.Bot;
using EpicFreeGamesBot.Application.Bot.Commands;
using EpicFreeGamesBot.Application.Giveaways;
using EpicFreeGamesBot.Application.Owner;
using EpicFreeGamesBot.Domain.Users;
using Microsoft.Extensions.DependencyInjection;

namespace EpicFreeGamesBot.IntegrationTests;

/// <summary>Сценарии этапа 1 целиком: команды → Mediator → домен → PostgreSQL → «отправленные» сообщения.</summary>
public class BotFlowTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>
{
    private static readonly TelegramUserInfo Owner = new(1001, "Owner", "owner");
    private static readonly TelegramUserInfo Friend = new(2002, "Friend", "friend");
    private static readonly TelegramUserInfo Stranger = new(3003, "Stranger", null);

    private static readonly DateTime WeekStart = DateTime.UtcNow.Date.AddDays(-1);
    private static readonly TimeSpan Week = TimeSpan.FromDays(7);

    [Fact]
    public async Task Owner_claim_registration_approval_and_game_buttons()
    {
        postgres.RequireDocker();
        await using var app = await TestApp.StartAsync(postgres);
        var messenger = app.Messenger;

        // Холодный старт: первый Owner через одноразовый код.
        var code = app.Services.GetRequiredService<OwnerClaimCodeStore>().Generate();
        await app.SendAsync(new ClaimOwnerCommand(Owner, Owner.Id, "WRONG"));
        await app.SendAsync(new ClaimOwnerCommand(Owner, Owner.Id, code));
        Assert.Contains(messenger.To(Owner.Id), m => m.Message.Html.Contains("владелец"));
        await app.SendAsync(new ClaimOwnerCommand(Stranger, Stranger.Id, code));
        Assert.Contains(messenger.To(Stranger.Id), m => m.Message.Html == BotTexts.Html(BotTexts.Unknown));

        // Текущая раздача запоминается первой проверкой без рассылки.
        app.Epic.Offers = [FakeEpicClient.Offer("Alpha", WeekStart, Week)];
        await RunEpicCheckAsync(app);
        Assert.DoesNotContain(messenger.Sent, m => m.Message.Html.Contains("Alpha"));

        // Заявка: пользователь получает «частный бот», админ — кнопки.
        await app.SendAsync(new StartCommand(Friend, Friend.Id));
        Assert.Contains(messenger.To(Friend.Id), m => m.Message.Html.Contains("частный бот"));
        var request = Assert.Single(messenger.To(Owner.Id), m => m.Message.Html.Contains("Новая заявка"));
        Assert.Contains("@friend", request.Message.Html);

        // До одобрения команды закрыты.
        await app.SendAsync(new ShowFreeGamesCommand(Friend, Friend.Id));
        Assert.DoesNotContain(messenger.To(Friend.Id), m => m.Message.Html.Contains("Alpha"));

        // Одобрение кнопкой: пользователь получает приветствие и текущие раздачи с кнопками.
        var friendId = await UserIdAsync(app, Friend.Id);
        await app.SendAsync(new ModerationButtonCommand(Owner, Owner.Id, request.MessageId, "cb-1", Approve: true, friendId));
        Assert.Contains(messenger.To(Friend.Id), m => m.Message.Html.Contains("одобрена"));
        var alpha = Assert.Single(messenger.To(Friend.Id), m => m.Message.Html.Contains("Alpha"));
        Assert.NotNull(alpha.Message.Buttons);
        Assert.Contains(messenger.Edits, e => e.MessageId == request.MessageId && e.Buttons![0][0].Text.Contains("Одобрил"));

        // Повторное нажатие — «уже обработано»; обычному пользователю модерация недоступна.
        await app.SendAsync(new ModerationButtonCommand(Owner, Owner.Id, request.MessageId, "cb-2", Approve: false, friendId));
        Assert.Contains(messenger.Answers, a => a.CallbackQueryId == "cb-2" && a.Text!.StartsWith("Уже обработано"));
        await app.SendAsync(new ModerationButtonCommand(Friend, Friend.Id, request.MessageId, "cb-3", Approve: true, friendId));
        Assert.Contains(messenger.Answers, a => a == ("cb-3", BotTexts.NotEnoughRights));

        // «Игнорировать» под раздачей: статус сохранён, кнопки сменились на «Игнорируется / Отменить».
        var alphaId = await GameIdAsync(app, "Alpha");
        await app.SendAsync(new GameButtonCommand(Friend, Friend.Id, alpha.MessageId, "cb-4", ButtonAction.Ignore, alphaId));
        Assert.Equal(UserGameStatus.Ignored, await GameStatusAsync(app, Friend.Id, alphaId));
        Assert.Contains(messenger.Edits, e => e.MessageId == alpha.MessageId && e.Buttons![0][0].Text == BotTexts.IgnoredLabel);

        // /free показывает и игру со статусом, но без кнопок.
        var before = messenger.To(Friend.Id).Count;
        await app.SendAsync(new ShowFreeGamesCommand(Friend, Friend.Id));
        var shown = Assert.Single(messenger.To(Friend.Id).Skip(before));
        Assert.Null(shown.Message.Buttons);
        Assert.Contains(BotTexts.IgnoredLabel, shown.Message.Html);

        // «Отменить» снимает статус.
        await app.SendAsync(new GameButtonCommand(Friend, Friend.Id, alpha.MessageId, "cb-5", ButtonAction.ClearStatus, alphaId));
        Assert.Null(await GameStatusAsync(app, Friend.Id, alphaId));
    }

    [Fact]
    public async Task Epic_check_notifies_each_user_once_and_respects_ignored_games()
    {
        postgres.RequireDocker();
        await using var app = await TestApp.StartAsync(postgres);
        var messenger = app.Messenger;
        await ClaimOwnerAsync(app);
        await ApproveFriendAsync(app);

        app.Epic.Offers = [FakeEpicClient.Offer("Alpha", WeekStart.AddDays(-7), Week)];
        await RunEpicCheckAsync(app); // первая проверка: только запомнить

        var alphaId = await GameIdAsync(app, "Alpha");
        await app.SendAsync(new GameButtonCommand(Friend, Friend.Id, 0, "cb", ButtonAction.Ignore, alphaId));

        // Новая неделя: Alpha раздают снова (новая раздача той же игры) и появилась Beta.
        app.Epic.Offers =
        [
            FakeEpicClient.Offer("Alpha", WeekStart, Week),
            FakeEpicClient.Offer("Beta", WeekStart, Week),
        ];
        var result = await RunEpicCheckAsync(app);
        Assert.True(result.Success);
        Assert.Equal(2, result.NewGiveaways);

        Assert.Single(messenger.To(Owner.Id), m => m.Message.Html.Contains("Alpha"));
        Assert.Single(messenger.To(Owner.Id), m => m.Message.Html.Contains("Beta"));
        Assert.DoesNotContain(messenger.To(Friend.Id), m => m.Message.Html.Contains("Alpha")); // игнорирует
        Assert.Single(messenger.To(Friend.Id), m => m.Message.Html.Contains("Beta"));

        // Повторная проверка ничего не дублирует.
        var sentBefore = messenger.Sent.Count;
        var again = await RunEpicCheckAsync(app);
        Assert.Equal(0, again.NewGiveaways);
        Assert.Equal(sentBefore, messenger.Sent.Count);
    }

    [Fact]
    public async Task Epic_failures_alert_admins_once_and_recovery_is_reported()
    {
        postgres.RequireDocker();
        await using var app = await TestApp.StartAsync(postgres);
        var messenger = app.Messenger;
        await ClaimOwnerAsync(app);

        app.Epic.Fail = true;
        for (var attempt = 1; attempt <= EpicCheckService.AlertAfterFailures + 1; attempt++)
        {
            Assert.False((await RunEpicCheckAsync(app)).Success);
        }

        Assert.Single(messenger.To(Owner.Id), m => m.Message.Html.Contains("Epic недоступен"));

        app.Epic.Fail = false;
        Assert.True((await RunEpicCheckAsync(app)).Success);
        Assert.Single(messenger.To(Owner.Id), m => m.Message.Html == BotTexts.EpicRecovered);
    }

    private static async Task ClaimOwnerAsync(TestApp app)
    {
        var code = app.Services.GetRequiredService<OwnerClaimCodeStore>().Generate();
        await app.SendAsync(new ClaimOwnerCommand(Owner, Owner.Id, code));
    }

    private static async Task ApproveFriendAsync(TestApp app)
    {
        await app.SendAsync(new StartCommand(Friend, Friend.Id));
        var friendId = await UserIdAsync(app, Friend.Id);
        await app.SendAsync(new ModerationButtonCommand(Owner, Owner.Id, 0, "approve", Approve: true, friendId));
    }

    private static Task<EpicCheckResult> RunEpicCheckAsync(TestApp app) =>
        app.InScopeAsync(services =>
            services.GetRequiredService<EpicCheckService>().RunAsync(TestContext.Current.CancellationToken));

    private static Task<Guid> UserIdAsync(TestApp app, long telegramId) =>
        app.InScopeAsync(async services =>
            (await services.GetRequiredService<IUserRepository>()
                .GetByTelegramIdAsync(telegramId, TestContext.Current.CancellationToken))!.Id);

    private static Task<UserGameStatus?> GameStatusAsync(TestApp app, long telegramId, Guid gameId) =>
        app.InScopeAsync(async services =>
            (await services.GetRequiredService<IUserRepository>()
                .GetByTelegramIdAsync(telegramId, TestContext.Current.CancellationToken))!.GetGameStatus(gameId));

    private static Task<Guid> GameIdAsync(TestApp app, string title) =>
        app.InScopeAsync(async services =>
            (await services.GetRequiredService<Domain.Games.IGameRepository>()
                .FindByNormalizedTitleAsync(title.ToLowerInvariant(), TestContext.Current.CancellationToken))!.Id);
}
