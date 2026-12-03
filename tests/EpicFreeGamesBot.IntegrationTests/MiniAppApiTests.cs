using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using EpicFreeGamesBot.Application.Bot;
using EpicFreeGamesBot.Application.Bot.Commands;
using EpicFreeGamesBot.Application.Giveaways;
using EpicFreeGamesBot.Application.MiniApp;
using EpicFreeGamesBot.Application.Owner;
using EpicFreeGamesBot.Domain.Games;
using EpicFreeGamesBot.Domain.Users;
using EpicFreeGamesBot.Infrastructure.Persistence;
using EpicFreeGamesBot.Infrastructure.Telegram;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace EpicFreeGamesBot.IntegrationTests;

/// <summary>
/// API Mini App (этап 2) через HTTP: аутентификация по initData, подписанному тестовым токеном,
/// настоящий PostgreSQL и согласованность с кнопками в чате (DESIGN.md §5.5, §7.3).
/// </summary>
public class MiniAppApiTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>
{
    private static readonly TelegramUserInfo Owner = new(1001, "Owner", "owner");
    private static readonly TelegramUserInfo Friend = new(2002, "Friend", "friend");
    private static readonly TelegramUserInfo Pending = new(3003, "Pending", null);
    private static readonly TelegramUserInfo Stranger = new(4004, "Stranger", null);

    private static readonly DateTime WeekStart = DateTime.UtcNow.Date.AddDays(-1);
    private static readonly TimeSpan Week = TimeSpan.FromDays(7);

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
    };

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Access_requires_valid_init_data_and_approved_user()
    {
        postgres.RequireDocker();
        await using var app = await StartWithUsersAsync();
        using var client = app.CreateClient();

        // Без заголовка и с подделанной подписью — 401.
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/me", Ct)).StatusCode);
        var forged = Request(HttpMethod.Get, "/api/me", Friend);
        forged.Headers.Authorization = new AuthenticationHeaderValue(
            "tma", forged.Headers.Authorization!.Parameter!.Replace(Friend.Id.ToString(), Owner.Id.ToString()));
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.SendAsync(forged, Ct)).StatusCode);

        // Подпись от другого бота — 401.
        var otherBot = new HttpRequestMessage(HttpMethod.Get, "/api/me");
        otherBot.Headers.Authorization = new AuthenticationHeaderValue("tma", InitData(Friend, "999:other-bot"));
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.SendAsync(otherBot, Ct)).StatusCode);

        // Подлинный, но без доступа: заявка на рассмотрении или вообще не писал боту — 403.
        Assert.Equal(HttpStatusCode.Forbidden, (await client.SendAsync(Request(HttpMethod.Get, "/api/me", Pending), Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.SendAsync(Request(HttpMethod.Get, "/api/me", Stranger), Ct)).StatusCode);

        // Одобренный — профиль с ролью.
        var me = await GetAsync<MeDto>(client, "/api/me", Owner);
        Assert.Equal("owner", me.Role);
        Assert.True(me.NotificationsEnabled);
        Assert.Equal("Asia/Tashkent", me.TimeZone);
        Assert.Equal("user", (await GetAsync<MeDto>(client, "/api/me", Friend)).Role);
    }

    [Fact]
    public async Task Statuses_are_shared_between_mini_app_and_chat_buttons()
    {
        postgres.RequireDocker();
        await using var app = await StartWithUsersAsync();
        using var client = app.CreateClient();
        var alphaId = await GameIdAsync(app, "Alpha");
        var betaId = await GameIdAsync(app, "Beta");

        // Сообщение рассылки о Beta с кнопками «В коллекцию» / «Игнорировать».
        var betaMessage = Assert.Single(app.Messenger.To(Friend.Id), m => m.Message.Html.Contains("Beta"));
        Assert.NotNull(betaMessage.Message.Buttons);

        // Mini App → чат: Beta в коллекции через Mini App; /free показывает её со статусом и без кнопок.
        await SendOkAsync(client, Request(HttpMethod.Put, $"/api/my/games/{betaId}", Friend, new { status = "collection" }));
        var beta = Assert.Single(await GetAsync<List<MyGameDto>>(client, "/api/my/games?status=collection", Friend));
        Assert.Equal("Beta", beta.Title);
        Assert.Equal(GameSource.Catalog, beta.Source);
        Assert.Equal("https://store.epicgames.com/ru/p/beta", beta.StoreUrl);

        var before = app.Messenger.To(Friend.Id).Count;
        await app.SendAsync(new ShowFreeGamesCommand(Friend, Friend.Id));
        var shownBeta = Assert.Single(app.Messenger.To(Friend.Id).Skip(before));
        Assert.Null(shownBeta.Message.Buttons);
        Assert.Contains(BotTexts.InCollectionLabel, shownBeta.Message.Html);

        // Чат → Mini App: устаревшая кнопка «Игнорировать» под рассылкой работает идемпотентно,
        // перерисовывает кнопки по текущему статусу, и перенос виден в Mini App (источник записи сохраняется).
        await app.SendAsync(new GameButtonCommand(Friend, Friend.Id, betaMessage.MessageId, "cb-1", ButtonAction.Ignore, betaId));
        Assert.Contains(app.Messenger.Edits, e => e.MessageId == betaMessage.MessageId && e.Buttons![0][0].Text == BotTexts.IgnoredLabel);
        var ignored = Assert.Single(await GetAsync<List<MyGameDto>>(client, "/api/my/games?status=ignored", Friend));
        Assert.Equal(betaId, ignored.Id);
        Assert.Equal(GameSource.Catalog, ignored.Source);
        Assert.Empty(await GetAsync<List<MyGameDto>>(client, "/api/my/games?status=collection", Friend));

        // «Отменить» в чате → в Mini App пусто; «В коллекцию» в чате → новая запись с источником «раздача».
        await app.SendAsync(new GameButtonCommand(Friend, Friend.Id, betaMessage.MessageId, "cb-2", ButtonAction.ClearStatus, betaId));
        Assert.Empty(await GetAsync<List<MyGameDto>>(client, "/api/my/games?status=ignored", Friend));
        await app.SendAsync(new GameButtonCommand(Friend, Friend.Id, betaMessage.MessageId, "cb-3", ButtonAction.AddToCollection, betaId));
        Assert.Equal(GameSource.Giveaway, Assert.Single(await GetAsync<List<MyGameDto>>(client, "/api/my/games?status=collection", Friend)).Source);

        // Прошлая раздача Alpha — из каталога; повтор PUT безопасен; сортировка по названию.
        await SendOkAsync(client, Request(HttpMethod.Put, $"/api/my/games/{alphaId}", Friend, new { status = "collection" }));
        await SendOkAsync(client, Request(HttpMethod.Put, $"/api/my/games/{alphaId}", Friend, new { status = "collection" }));
        var byTitle = await GetAsync<List<MyGameDto>>(client, "/api/my/games?status=collection&sort=title", Friend);
        Assert.Equal(["Alpha", "Beta"], byTitle.Select(game => game.Title));

        // Удаление из Mini App; повторное удаление безопасно.
        await SendOkAsync(client, Request(HttpMethod.Delete, $"/api/my/games/{alphaId}", Friend));
        await SendOkAsync(client, Request(HttpMethod.Delete, $"/api/my/games/{alphaId}", Friend));
        Assert.Equal(["Beta"], (await GetAsync<List<MyGameDto>>(client, "/api/my/games?status=collection", Friend)).Select(game => game.Title));
        Assert.Null(await GameStatusAsync(app, Friend.Id, alphaId));
    }

    [Fact]
    public async Task Catalog_lists_only_giveaway_games_newest_first_with_my_status()
    {
        postgres.RequireDocker();
        await using var app = await StartWithUsersAsync();
        using var client = app.CreateClient();
        var alphaId = await GameIdAsync(app, "Alpha");

        // Игра без раздач (как после импорта) в каталог не попадает.
        await app.InScopeAsync(async services =>
        {
            var games = services.GetRequiredService<IGameRepository>();
            games.Add(Game.FromEpic(new EpicGameData("Imported Only", "ns-imp", "id-imp", null, null), DateTime.UtcNow));
            await services.GetRequiredService<Domain.SeedWork.IUnitOfWork>().SaveChangesAsync(Ct);
            return 0;
        });
        await SendOkAsync(client, Request(HttpMethod.Put, $"/api/my/games/{alphaId}", Friend, new { status = "ignored" }));

        var page = await GetAsync<CatalogPageDto>(client, "/api/giveaways", Friend);
        Assert.Equal(2, page.Total);
        Assert.Equal(["Beta", "Alpha"], page.Items.Select(game => game.Title)); // Beta раздают сейчас, Alpha — неделю назад
        var beta = page.Items[0];
        Assert.True(beta.IsActive);
        Assert.Null(beta.MyStatus);
        var alpha = page.Items[1];
        Assert.False(alpha.IsActive);
        Assert.Equal(UserGameStatus.Ignored, alpha.MyStatus);
        Assert.Single(alpha.Giveaways);

        // Поиск без учёта регистра и знаков ™; у другого пользователя — свой статус.
        var found = await GetAsync<CatalogPageDto>(client, "/api/giveaways?q=ALPHA%E2%84%A2", Owner);
        var ownerAlpha = Assert.Single(found.Items);
        Assert.Equal(alphaId, ownerAlpha.Id);
        Assert.Null(ownerAlpha.MyStatus);

        Assert.Empty((await GetAsync<CatalogPageDto>(client, "/api/giveaways?page=2", Friend)).Items);
    }

    [Fact]
    public async Task Notifications_toggle_and_validation_errors()
    {
        postgres.RequireDocker();
        await using var app = await StartWithUsersAsync();
        using var client = app.CreateClient();

        await SendOkAsync(client, Request(HttpMethod.Patch, "/api/me/notifications", Friend, new { enabled = false }));
        Assert.False((await GetAsync<MeDto>(client, "/api/me", Friend)).NotificationsEnabled);
        await SendOkAsync(client, Request(HttpMethod.Patch, "/api/me/notifications", Friend, new { enabled = true }));
        Assert.True((await GetAsync<MeDto>(client, "/api/me", Friend)).NotificationsEnabled);

        Assert.Equal(HttpStatusCode.BadRequest, await StatusAsync(client, Request(HttpMethod.Patch, "/api/me/notifications", Friend, new { })));
        Assert.Equal(HttpStatusCode.BadRequest, await StatusAsync(client, Request(HttpMethod.Get, "/api/my/games", Friend)));
        Assert.Equal(HttpStatusCode.BadRequest, await StatusAsync(client, Request(HttpMethod.Get, "/api/my/games?status=1", Friend)));
        Assert.Equal(HttpStatusCode.BadRequest, await StatusAsync(client, Request(HttpMethod.Get, "/api/my/games?status=collection&sort=x", Friend)));

        var alphaId = await GameIdAsync(app, "Alpha");
        Assert.Equal(HttpStatusCode.BadRequest, await StatusAsync(client, Request(HttpMethod.Put, $"/api/my/games/{alphaId}", Friend, new { status = "owned" })));
        Assert.Equal(HttpStatusCode.BadRequest, await StatusAsync(client, Request(HttpMethod.Put, $"/api/my/games/{alphaId}", Friend, new { status = 1 })));
        Assert.Equal(HttpStatusCode.NotFound, await StatusAsync(client, Request(HttpMethod.Put, $"/api/my/games/{Guid.NewGuid()}", Friend, new { status = "collection" })));
    }

    [Fact]
    public async Task Maintenance_mode_closes_mini_app_for_regular_users_only()
    {
        postgres.RequireDocker();
        await using var app = await StartWithUsersAsync();
        using var client = app.CreateClient();

        await app.InScopeAsync(services =>
            services.GetRequiredService<AppDbContext>().Database
                .ExecuteSqlRawAsync("update bot_settings set maintenance_mode = true", Ct));

        Assert.Equal(HttpStatusCode.ServiceUnavailable, await StatusAsync(client, Request(HttpMethod.Get, "/api/me", Friend)));
        Assert.Equal(HttpStatusCode.OK, await StatusAsync(client, Request(HttpMethod.Get, "/api/me", Owner)));
    }

    [Fact]
    public async Task Cors_allows_only_the_mini_app_origin()
    {
        postgres.RequireDocker();
        await using var app = await StartWithUsersAsync();
        using var client = app.CreateClient();

        var allowed = await client.SendAsync(Preflight(TestApp.MiniAppOrigin), Ct);
        Assert.Equal(TestApp.MiniAppOrigin, allowed.Headers.GetValues("Access-Control-Allow-Origin").Single());
        Assert.Contains("ngrok-skip-browser-warning", string.Join(',', allowed.Headers.GetValues("Access-Control-Allow-Headers")), StringComparison.OrdinalIgnoreCase);

        var denied = await client.SendAsync(Preflight("https://evil.example"), Ct);
        Assert.False(denied.Headers.Contains("Access-Control-Allow-Origin"));

        static HttpRequestMessage Preflight(string origin)
        {
            var request = new HttpRequestMessage(HttpMethod.Options, "/api/my/games/00000000-0000-0000-0000-000000000001");
            request.Headers.Add("Origin", origin);
            request.Headers.Add("Access-Control-Request-Method", "PUT");
            request.Headers.Add("Access-Control-Request-Headers", "authorization,content-type,ngrok-skip-browser-warning");
            return request;
        }
    }

    /// <summary>
    /// Owner и одобренный Friend, Pending с заявкой; раздачи: Alpha (прошлая неделя, запомнена первой проверкой)
    /// и Beta (текущая, разослана обоим).
    /// </summary>
    private async Task<TestApp> StartWithUsersAsync()
    {
        var app = await TestApp.StartAsync(postgres);
        var code = app.Services.GetRequiredService<OwnerClaimCodeStore>().Generate();
        await app.SendAsync(new ClaimOwnerCommand(Owner, Owner.Id, code));

        await app.SendAsync(new StartCommand(Friend, Friend.Id));
        var friendId = await app.InScopeAsync(async services =>
            (await services.GetRequiredService<IUserRepository>().GetByTelegramIdAsync(Friend.Id, Ct))!.Id);
        await app.SendAsync(new ModerationButtonCommand(Owner, Owner.Id, 0, "approve", Approve: true, friendId));
        await app.SendAsync(new StartCommand(Pending, Pending.Id));

        app.Epic.Offers = [FakeEpicClient.Offer("Alpha", WeekStart.AddDays(-7), Week)];
        await RunEpicCheckAsync(app);
        app.Epic.Offers = [FakeEpicClient.Offer("Beta", WeekStart, Week)];
        await RunEpicCheckAsync(app);
        return app;
    }

    private static Task<EpicCheckResult> RunEpicCheckAsync(TestApp app) =>
        app.InScopeAsync(services => services.GetRequiredService<EpicCheckService>().RunAsync(Ct));

    private static string InitData(TelegramUserInfo user, string botToken = TestApp.BotToken) =>
        TelegramInitData.Sign(
            new Dictionary<string, string>
            {
                ["user"] = JsonSerializer.Serialize(new { id = user.Id, first_name = user.Name, username = user.Username }),
                ["auth_date"] = DateTimeOffset.UtcNow.ToUnixTimeSeconds().ToString(),
                ["query_id"] = "test",
            },
            botToken);

    private static HttpRequestMessage Request(HttpMethod method, string url, TelegramUserInfo user, object? body = null)
    {
        var request = new HttpRequestMessage(method, url);
        request.Headers.Authorization = new AuthenticationHeaderValue("tma", InitData(user));
        if (body is not null)
        {
            request.Content = JsonContent.Create(body);
        }

        return request;
    }

    private static async Task<T> GetAsync<T>(HttpClient client, string url, TelegramUserInfo user)
    {
        using var response = await client.SendAsync(Request(HttpMethod.Get, url, user), Ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<T>(Json, Ct))!;
    }

    private static async Task SendOkAsync(HttpClient client, HttpRequestMessage request)
    {
        using var response = await client.SendAsync(request, Ct);
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
    }

    private static async Task<HttpStatusCode> StatusAsync(HttpClient client, HttpRequestMessage request)
    {
        using var response = await client.SendAsync(request, Ct);
        return response.StatusCode;
    }

    private static Task<Guid> GameIdAsync(TestApp app, string title) =>
        app.InScopeAsync(async services =>
            (await services.GetRequiredService<IGameRepository>().FindByNormalizedTitleAsync(title.ToLowerInvariant(), Ct))!.Id);

    private static Task<UserGameStatus?> GameStatusAsync(TestApp app, long telegramId, Guid gameId) =>
        app.InScopeAsync(async services =>
            (await services.GetRequiredService<IUserRepository>().GetByTelegramIdAsync(telegramId, Ct))!.GetGameStatus(gameId));
}
