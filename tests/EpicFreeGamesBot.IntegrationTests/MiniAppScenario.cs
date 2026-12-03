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

/// <summary>Общий сценарий и HTTP-помощники для тестов API Mini App и админ-панели.</summary>
internal static class MiniAppScenario
{
    public static readonly TelegramUserInfo Owner = new(1001, "Owner", "owner");
    public static readonly TelegramUserInfo Friend = new(2002, "Friend", "friend");
    public static readonly TelegramUserInfo Pending = new(3003, "Pending", null);
    public static readonly TelegramUserInfo Stranger = new(4004, "Stranger", null);

    public static readonly DateTime WeekStart = DateTime.UtcNow.Date.AddDays(-1);
    public static readonly TimeSpan Week = TimeSpan.FromDays(7);

    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
    };

    public static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>
    /// Owner и одобренный Friend, Pending с заявкой; раздачи: Alpha (прошлая неделя, запомнена первой проверкой)
    /// и Beta (текущая, разослана обоим).
    /// </summary>
    public static async Task<TestApp> StartWithUsersAsync(PostgresFixture postgres)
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

    public static Task<EpicCheckResult> RunEpicCheckAsync(TestApp app) =>
        app.InScopeAsync(services => services.GetRequiredService<EpicCheckService>().RunAsync(Ct));

    public static string InitData(TelegramUserInfo user, string botToken = TestApp.BotToken) =>
        TelegramInitData.Sign(
            new Dictionary<string, string>
            {
                ["user"] = JsonSerializer.Serialize(new { id = user.Id, first_name = user.Name, username = user.Username }),
                ["auth_date"] = DateTimeOffset.UtcNow.ToUnixTimeSeconds().ToString(),
                ["query_id"] = "test",
            },
            botToken);

    public static HttpRequestMessage Request(HttpMethod method, string url, TelegramUserInfo user, object? body = null)
    {
        var request = new HttpRequestMessage(method, url);
        request.Headers.Authorization = new AuthenticationHeaderValue("tma", InitData(user));
        if (body is not null)
        {
            request.Content = JsonContent.Create(body);
        }

        return request;
    }

    public static async Task<T> GetAsync<T>(HttpClient client, string url, TelegramUserInfo user)
    {
        using var response = await client.SendAsync(Request(HttpMethod.Get, url, user), Ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<T>(Json, Ct))!;
    }

    public static async Task SendOkAsync(HttpClient client, HttpRequestMessage request)
    {
        using var response = await client.SendAsync(request, Ct);
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
    }

    public static async Task<HttpStatusCode> StatusAsync(HttpClient client, HttpRequestMessage request)
    {
        using var response = await client.SendAsync(request, Ct);
        return response.StatusCode;
    }

    public static Task<Guid> GameIdAsync(TestApp app, string title) =>
        app.InScopeAsync(async services =>
            (await services.GetRequiredService<IGameRepository>().FindByNormalizedTitleAsync(title.ToLowerInvariant(), Ct))!.Id);

    public static Task<UserGameStatus?> GameStatusAsync(TestApp app, long telegramId, Guid gameId) =>
        app.InScopeAsync(async services =>
            (await services.GetRequiredService<IUserRepository>().GetByTelegramIdAsync(telegramId, Ct))!.GetGameStatus(gameId));
}
