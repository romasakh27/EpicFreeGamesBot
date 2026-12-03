using System.Net;
using System.Net.Http.Json;
using EpicFreeGamesBot.Application.Admin;
using EpicFreeGamesBot.Application.Bot;
using EpicFreeGamesBot.Application.Bot.Commands;
using EpicFreeGamesBot.Application.MiniApp;
using EpicFreeGamesBot.Domain.Users;
using Microsoft.Extensions.DependencyInjection;
using static EpicFreeGamesBot.IntegrationTests.MiniAppScenario;

namespace EpicFreeGamesBot.IntegrationTests;

/// <summary>
/// API админ-панели (этап 3, DESIGN.md §4.4): заявки, пользователи, роли, статус бота, настройки.
/// Права проверяются и политиками (Admin/Owner), и правилами агрегата User (§6.2).
/// </summary>
public class AdminApiTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>
{
    [Fact]
    public async Task Admin_api_is_closed_to_regular_users_and_owner_only_parts_to_admins()
    {
        postgres.RequireDocker();
        await using var app = await StartWithUsersAsync(postgres);
        using var client = app.CreateClient();

        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/admin/users", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, await StatusAsync(client, Request(HttpMethod.Get, "/api/admin/users", Friend)));
        Assert.Equal(HttpStatusCode.Forbidden, await StatusAsync(client, Request(HttpMethod.Get, "/api/admin/status", Pending)));

        // Owner делает Friend админом: тот видит заявки и статус, но не настройки и не роли.
        var friendId = await UserIdAsync(app, Friend);
        await SendOkAsync(client, Request(HttpMethod.Patch, $"/api/admin/users/{friendId}/role", Owner, new { role = "admin" }));
        Assert.Contains(app.Messenger.To(Friend.Id), m => m.Message.Html == BotTexts.Html(BotTexts.AdminGranted));
        Assert.Equal("admin", (await GetAsync<MeDto>(client, "/api/me", Friend)).Role);

        Assert.Equal(HttpStatusCode.OK, await StatusAsync(client, Request(HttpMethod.Get, "/api/admin/users", Friend)));
        Assert.Equal(HttpStatusCode.OK, await StatusAsync(client, Request(HttpMethod.Get, "/api/admin/status", Friend)));
        Assert.Equal(HttpStatusCode.Forbidden, await StatusAsync(client, Request(HttpMethod.Get, "/api/admin/settings", Friend)));
        var ownerId = await UserIdAsync(app, Owner);
        Assert.Equal(HttpStatusCode.Forbidden, await StatusAsync(
            client, Request(HttpMethod.Patch, $"/api/admin/users/{ownerId}/role", Friend, new { role = "user" })));

        // Админ не трогает Owner и себя.
        Assert.Equal(HttpStatusCode.Forbidden, await StatusAsync(
            client, Request(HttpMethod.Patch, $"/api/admin/users/{ownerId}/status", Friend, new { status = "blocked" })));
        Assert.Equal(HttpStatusCode.Forbidden, await StatusAsync(
            client, Request(HttpMethod.Patch, $"/api/admin/users/{friendId}/status", Friend, new { status = "blocked" })));

        // Owner не передаётся и не снимается через панель; роль снимается.
        Assert.Equal(HttpStatusCode.BadRequest, await StatusAsync(
            client, Request(HttpMethod.Patch, $"/api/admin/users/{friendId}/role", Owner, new { role = "owner" })));
        Assert.Equal(HttpStatusCode.Forbidden, await StatusAsync(
            client, Request(HttpMethod.Patch, $"/api/admin/users/{ownerId}/role", Owner, new { role = "user" })));
        await SendOkAsync(client, Request(HttpMethod.Patch, $"/api/admin/users/{friendId}/role", Owner, new { role = "user" }));
        Assert.Contains(app.Messenger.To(Friend.Id), m => m.Message.Html == BotTexts.Html(BotTexts.AdminRevoked));
        Assert.Equal(HttpStatusCode.Forbidden, await StatusAsync(client, Request(HttpMethod.Get, "/api/admin/users", Friend)));
    }

    [Fact]
    public async Task Requests_and_user_statuses_are_managed_from_the_panel()
    {
        postgres.RequireDocker();
        await using var app = await StartWithUsersAsync(postgres);
        using var client = app.CreateClient();

        // Заявки: только Pending.
        var requests = await GetAsync<List<AdminUserDto>>(client, "/api/admin/users?status=pending", Owner);
        var request = Assert.Single(requests);
        Assert.Equal(Pending.Id, request.TelegramId);
        Assert.Equal("pending", request.Status);
        Assert.Equal("user", request.Role);

        // Все пользователи, новые сверху, со счётчиками игр.
        var all = await GetAsync<List<AdminUserDto>>(client, "/api/admin/users", Owner);
        Assert.Equal([Pending.Id, Friend.Id, Owner.Id], all.Select(user => user.TelegramId));
        Assert.Equal("owner", all[2].Role);

        // Одобрение из панели — как кнопкой в чате: приветствие и текущие раздачи (Beta).
        await SendOkAsync(client, Request(HttpMethod.Patch, $"/api/admin/users/{request.Id}/status", Owner, new { status = "approved" }));
        var toPending = app.Messenger.To(Pending.Id);
        Assert.Contains(toPending, m => m.Message.Html == BotTexts.Html(BotTexts.Approved));
        Assert.Contains(toPending, m => m.Message.Html.Contains("Beta"));
        Assert.Equal(HttpStatusCode.OK, await StatusAsync(client, Request(HttpMethod.Get, "/api/me", Pending)));
        Assert.Empty(await GetAsync<List<AdminUserDto>>(client, "/api/admin/users?status=pending", Owner));

        // Повтор безопасен; отклонить одобренного нельзя (409); вернуть в Pending — неверный запрос.
        await SendOkAsync(client, Request(HttpMethod.Patch, $"/api/admin/users/{request.Id}/status", Owner, new { status = "approved" }));
        Assert.Equal(HttpStatusCode.Conflict, await StatusAsync(
            client, Request(HttpMethod.Patch, $"/api/admin/users/{request.Id}/status", Owner, new { status = "rejected" })));
        Assert.Equal(HttpStatusCode.BadRequest, await StatusAsync(
            client, Request(HttpMethod.Patch, $"/api/admin/users/{request.Id}/status", Owner, new { status = "pending" })));
        Assert.Equal(HttpStatusCode.NotFound, await StatusAsync(
            client, Request(HttpMethod.Patch, $"/api/admin/users/{Guid.NewGuid()}/status", Owner, new { status = "blocked" })));

        // Блокировка закрывает Mini App и бота; разблокировка возвращает доступ с сообщением.
        var friendId = await UserIdAsync(app, Friend);
        await SendOkAsync(client, Request(HttpMethod.Patch, $"/api/admin/users/{friendId}/status", Owner, new { status = "blocked" }));
        Assert.Equal(HttpStatusCode.Forbidden, await StatusAsync(client, Request(HttpMethod.Get, "/api/me", Friend)));
        var before = app.Messenger.To(Friend.Id).Count;
        await app.SendAsync(new ShowFreeGamesCommand(Friend, Friend.Id));
        Assert.Equal(BotTexts.Html(BotTexts.Blocked), Assert.Single(app.Messenger.To(Friend.Id).Skip(before)).Message.Html);

        await SendOkAsync(client, Request(HttpMethod.Patch, $"/api/admin/users/{friendId}/status", Owner, new { status = "approved" }));
        Assert.Equal(BotTexts.Html(BotTexts.Unblocked), app.Messenger.To(Friend.Id)[^1].Message.Html);
        Assert.Equal(HttpStatusCode.OK, await StatusAsync(client, Request(HttpMethod.Get, "/api/me", Friend)));
        Assert.Equal(HttpStatusCode.BadRequest, await StatusAsync(client, Request(HttpMethod.Get, "/api/admin/users?status=x", Owner)));
    }

    [Fact]
    public async Task Bot_status_and_manual_epic_check()
    {
        postgres.RequireDocker();
        await using var app = await StartWithUsersAsync(postgres);
        using var client = app.CreateClient();
        var next = DateTime.UtcNow.AddHours(2);
        app.Scheduler.NextCheck = next;

        // Неудачная проверка попадает в «последние ошибки».
        app.Epic.Fail = true;
        await RunEpicCheckAsync(app);

        // Игра из личного импорта Excel в счётчик игр не входит: считаются только игры из раздач.
        await app.InScopeAsync(async services =>
        {
            services.GetRequiredService<Domain.Games.IGameRepository>()
                .Add(Domain.Games.Game.FromImport("Imported Only", null, DateTime.UtcNow));
            await services.GetRequiredService<Domain.SeedWork.IUnitOfWork>().SaveChangesAsync(Ct);
            return 0;
        });

        var status = await GetAsync<BotStatusDto>(client, "/api/admin/status", Owner);
        Assert.True(status.SchedulerEnabled);
        Assert.Equal(180, status.EpicCheckIntervalMinutes);
        Assert.Equal(next, status.NextCheckAt!.Value, TimeSpan.FromSeconds(1));
        Assert.False(status.LastCheck!.Success);
        Assert.Contains("Epic is down", status.LastCheck.Error);
        Assert.Contains("Epic is down", Assert.Single(status.RecentErrors).Error);
        Assert.Equal(new BotCountsDto(1, 2, 0, 0, 2, 2, 1), status.Counts);
        Assert.False(string.IsNullOrWhiteSpace(status.Version));

        using var response = await client.SendAsync(Request(HttpMethod.Post, "/api/admin/epic-check", Owner), Ct);
        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        Assert.Equal(1, app.Scheduler.Triggered);
    }

    [Fact]
    public async Task Owner_changes_settings_and_new_interval_is_applied_without_restart()
    {
        postgres.RequireDocker();
        await using var app = await StartWithUsersAsync(postgres);
        using var client = app.CreateClient();

        var settings = await GetAsync<SettingsDto>(client, "/api/admin/settings", Owner);
        Assert.Equal(new SettingsDto(180, "UZ", "ru", "Asia/Tashkent", true, false, settings.UpdatedAt), settings);

        // Ошибки проверки — по полям, ничего не сохраняется.
        using (var invalid = await client.SendAsync(Request(HttpMethod.Put, "/api/admin/settings", Owner, Body(5, "Uzbekistan")), Ct))
        {
            Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
            var problem = await invalid.Content.ReadFromJsonAsync<ValidationProblem>(Json, Ct);
            Assert.Equal(["epicCheckInterval", "epicCountry"], problem!.Errors.Keys.Order());
        }

        Assert.Equal(HttpStatusCode.BadRequest, await StatusAsync(
            client, Request(HttpMethod.Put, "/api/admin/settings", Owner, new { epicCheckIntervalMinutes = 60 })));
        Assert.Empty(app.Scheduler.Reschedules);

        // Новый интервал → перепланировка; повтор тех же значений ничего не перепланирует.
        var saved = await PutSettingsAsync(client, Body(30, "kz"));
        Assert.Equal(30, saved.EpicCheckIntervalMinutes);
        Assert.Equal("KZ", saved.EpicCountry);
        Assert.Equal([TimeSpan.FromMinutes(30)], app.Scheduler.Reschedules);
        await PutSettingsAsync(client, Body(30, "KZ"));
        Assert.Single(app.Scheduler.Reschedules);
        Assert.Equal(30, (await GetAsync<BotStatusDto>(client, "/api/admin/status", Owner)).EpicCheckIntervalMinutes);

        // Режим обслуживания и закрытый приём заявок применяются сразу.
        await PutSettingsAsync(client, Body(30, "KZ", registrationOpen: false, maintenanceMode: true));
        Assert.Single(app.Scheduler.Reschedules);
        Assert.Equal(HttpStatusCode.ServiceUnavailable, await StatusAsync(client, Request(HttpMethod.Get, "/api/me", Friend)));
        Assert.Equal(HttpStatusCode.OK, await StatusAsync(client, Request(HttpMethod.Get, "/api/me", Owner)));

        await PutSettingsAsync(client, Body(30, "KZ", registrationOpen: false));
        await app.SendAsync(new StartCommand(Stranger, Stranger.Id));
        Assert.Equal(BotTexts.Html(BotTexts.RegistrationClosed), Assert.Single(app.Messenger.To(Stranger.Id)).Message.Html);

        static object Body(int minutes, string country, bool registrationOpen = true, bool maintenanceMode = false) => new
        {
            epicCheckIntervalMinutes = minutes,
            epicCountry = country,
            epicLocale = "ru",
            timeZoneId = "Asia/Tashkent",
            registrationOpen,
            maintenanceMode,
        };

        static async Task<SettingsDto> PutSettingsAsync(HttpClient client, object body)
        {
            using var response = await client.SendAsync(Request(HttpMethod.Put, "/api/admin/settings", Owner, body), Ct);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            return (await response.Content.ReadFromJsonAsync<SettingsDto>(Json, Ct))!;
        }
    }

    private static Task<Guid> UserIdAsync(TestApp app, TelegramUserInfo user) =>
        app.InScopeAsync(async services =>
            (await services.GetRequiredService<IUserRepository>().GetByTelegramIdAsync(user.Id, Ct))!.Id);

    private sealed record ValidationProblem(Dictionary<string, string[]> Errors);
}
