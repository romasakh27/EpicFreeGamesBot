using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using ClosedXML.Excel;
using EpicFreeGamesBot.Application.Bot.Commands;
using EpicFreeGamesBot.Application.Excel;
using EpicFreeGamesBot.Application.MiniApp;
using EpicFreeGamesBot.Domain.Games;
using EpicFreeGamesBot.Domain.Users;
using EpicFreeGamesBot.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using static EpicFreeGamesBot.IntegrationTests.MiniAppScenario;

namespace EpicFreeGamesBot.IntegrationTests;

/// <summary>
/// Excel (этап 4, DESIGN.md §4.5): шаблон и экспорт приходят в чат, импорт с отчётом ничего не перезаписывает
/// и не дублирует; импортированная игра связывается с будущей раздачей (§5.2).
/// </summary>
public class ExcelApiTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>
{
    [Fact]
    public async Task Import_adds_new_and_matched_games_reports_errors_and_is_idempotent()
    {
        postgres.RequireDocker();
        await using var app = await StartWithUsersAsync(postgres);
        using var client = app.CreateClient();
        var gamesBefore = await GameCountAsync(app);

        var file = Xlsx(
            ["Название*", "Ссылка на Epic", "Статус"],
            ["Alpha", null, null],                                                 // по названию, коллекция по умолчанию
            ["BETA™", "https://store.epicgames.com/ru/p/beta", "Игнор"],           // по slug из ссылки
            ["New Game", "https://store.epicgames.com/en-US/p/new-game", ""],      // новая игра со slug
            [null, null, null],                                                    // пустая строка пропускается
            ["alpha", null, "Игнор"],                                              // повтор в файле — «уже было»
            [null, null, "Игнор"],                                                 // ошибка: нет названия
            ["Gamma", null, "Купил"],                                              // ошибка: статус
            ["Delta", "https://example.com/delta", null]);                         // ошибка: ссылка не на Epic

        var report = await ImportAsync(client, Friend, file);
        Assert.Equal(3, report.Added);
        Assert.Equal(1, report.AlreadyHad);
        Assert.Equal(3, report.Failed);
        Assert.Equal([7, 8, 9], report.Errors.Select(error => error.Row));
        Assert.Contains("название", report.Errors[0].Reason);
        Assert.Contains("Купил", report.Errors[1].Reason);
        Assert.Contains("Epic", report.Errors[2].Reason);

        var collection = await GetAsync<List<MyGameDto>>(client, "/api/my/games?status=collection&sort=title", Friend);
        Assert.Equal(["Alpha", "New Game"], collection.Select(game => game.Title));
        Assert.All(collection, game => Assert.Equal(GameSource.Import, game.Source));
        Assert.Equal("https://store.epicgames.com/ru/p/new-game", collection[1].StoreUrl);
        Assert.Equal("Beta", Assert.Single(await GetAsync<List<MyGameDto>>(client, "/api/my/games?status=ignored", Friend)).Title);
        Assert.Equal(gamesBefore + 1, await GameCountAsync(app));

        // Повторный импорт того же файла ничего не добавляет и не дублирует игры.
        var again = await ImportAsync(client, Friend, file);
        Assert.Equal((0, 4, 3), (again.Added, again.AlreadyHad, again.Failed));
        Assert.Equal(gamesBefore + 1, await GameCountAsync(app));

        // Импорт не перезаписывает: Beta уже в игноре у Friend, в файле — коллекция.
        var conflict = await ImportAsync(client, Friend, Xlsx(["Название"], ["Beta"]));
        Assert.Equal((0, 1), (conflict.Added, conflict.AlreadyHad));
        Assert.Equal(UserGameStatus.Ignored, await GameStatusAsync(app, Friend.Id, await GameIdAsync(app, "Beta")));

        // Раздача импортированной игры находит её по названию: игра одна, статус пользователя учтён.
        app.Epic.Offers = [FakeEpicClient.Offer("New Game", WeekStart.AddDays(1), Week)];
        await RunEpicCheckAsync(app);
        Assert.Equal(gamesBefore + 1, await GameCountAsync(app));
        Assert.DoesNotContain(app.Messenger.To(Friend.Id), message => message.Message.Html.Contains("New Game"));
        Assert.Contains(app.Messenger.To(Owner.Id), message => message.Message.Html.Contains("New Game"));
    }

    [Fact]
    public async Task Template_and_export_are_sent_to_the_chat()
    {
        postgres.RequireDocker();
        await using var app = await StartWithUsersAsync(postgres);
        using var client = app.CreateClient();
        await ImportAsync(client, Friend, Xlsx(["Название", "Статус"], ["Alpha", "Коллекция"], ["Beta", "Игнор"]));

        await SendAcceptedAsync(client, Request(HttpMethod.Post, "/api/excel/template", Friend));
        var (templateChat, template) = Assert.Single(app.Messenger.Documents);
        Assert.Equal(Friend.Id, templateChat);
        Assert.EndsWith(".xlsx", template.FileName);
        using (var workbook = new XLWorkbook(new MemoryStream(template.Content)))
        {
            Assert.Equal("Название*", workbook.Worksheet(1).Cell(1, 1).GetString());
        }

        await SendAcceptedAsync(client, Request(HttpMethod.Post, "/api/excel/export", Friend));
        var export = app.Messenger.Documents[^1].Document;
        Assert.Contains("коллекции 1, в игноре 1", export.CaptionHtml);
        using (var workbook = new XLWorkbook(new MemoryStream(export.Content)))
        {
            var sheet = Assert.Single(workbook.Worksheets);
            Assert.Equal("Alpha", sheet.Cell(2, 1).GetString());
            Assert.Equal(ExcelColumns.Collection, sheet.Cell(2, 3).GetString());
            Assert.Equal("Beta", sheet.Cell(3, 1).GetString());
            Assert.Equal("https://store.epicgames.com/ru/p/beta", sheet.Cell(3, 2).GetString());
            Assert.Equal(ExcelColumns.Ignored, sheet.Cell(3, 3).GetString());
            Assert.True(sheet.Cell(2, 4).GetDateTime() > DateTime.Now.AddDays(-2));
        }
    }

    [Fact]
    public async Task Invalid_uploads_are_rejected_and_access_is_checked()
    {
        postgres.RequireDocker();
        await using var app = await StartWithUsersAsync(postgres);
        using var client = app.CreateClient();
        var valid = Xlsx(["Название"], ["Alpha"]);

        Assert.Equal(HttpStatusCode.Forbidden, await StatusAsync(client, Upload(Pending, valid)));
        Assert.Equal(HttpStatusCode.Forbidden, await StatusAsync(client, Request(HttpMethod.Post, "/api/excel/export", Pending)));
        Assert.Equal(HttpStatusCode.BadRequest, await StatusAsync(client, Upload(Friend, valid, "games.xls")));
        Assert.Equal(HttpStatusCode.BadRequest, await StatusAsync(client, Upload(Friend, "not excel"u8.ToArray())));
        Assert.Equal(HttpStatusCode.BadRequest, await StatusAsync(client, Upload(Friend, Xlsx(["Колонка 1"], ["Alpha"]))));
        Assert.Equal(HttpStatusCode.BadRequest, await StatusAsync(
            client, Request(HttpMethod.Post, "/api/excel/import", Friend, new { file = "x" })));
        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, await StatusAsync(
            client, Upload(Friend, new byte[(int)ExcelLimits.MaxFileBytes + 1])));
        Assert.Empty(await GetAsync<List<MyGameDto>>(client, "/api/my/games?status=collection", Friend));
    }

    private static async Task<ImportReportDto> ImportAsync(HttpClient client, TelegramUserInfo user, byte[] file)
    {
        using var response = await client.SendAsync(Upload(user, file), Ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<ImportReportDto>(Json, Ct))!;
    }

    private static HttpRequestMessage Upload(TelegramUserInfo user, byte[] file, string fileName = "games.xlsx")
    {
        var request = Request(HttpMethod.Post, "/api/excel/import", user);
        var content = new ByteArrayContent(file);
        content.Headers.ContentType = new MediaTypeHeaderValue("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet");
        request.Content = new MultipartFormDataContent { { content, "file", fileName } };
        return request;
    }

    private static async Task SendAcceptedAsync(HttpClient client, HttpRequestMessage request)
    {
        using var response = await client.SendAsync(request, Ct);
        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
    }

    private static Task<int> GameCountAsync(TestApp app) =>
        app.InScopeAsync(services => services.GetRequiredService<AppDbContext>().Games.CountAsync(Ct));

    private static byte[] Xlsx(params string?[][] rows)
    {
        using var workbook = new XLWorkbook();
        var sheet = workbook.AddWorksheet("Игры");
        for (var row = 0; row < rows.Length; row++)
        {
            for (var column = 0; column < rows[row].Length; column++)
            {
                if (rows[row][column] is { } value)
                {
                    sheet.Cell(row + 1, column + 1).Value = value;
                }
            }
        }

        using var stream = new MemoryStream();
        workbook.SaveAs(stream);
        return stream.ToArray();
    }
}
