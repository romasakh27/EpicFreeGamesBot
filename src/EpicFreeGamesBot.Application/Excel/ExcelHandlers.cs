using EpicFreeGamesBot.Application.Abstractions;
using EpicFreeGamesBot.Application.Bot;
using EpicFreeGamesBot.Application.MiniApp;
using EpicFreeGamesBot.Domain.Games;
using EpicFreeGamesBot.Domain.SeedWork;
using EpicFreeGamesBot.Domain.Settings;
using EpicFreeGamesBot.Domain.Users;
using Mediator;

namespace EpicFreeGamesBot.Application.Excel;

// Excel в Mini App (DESIGN.md §4.5): шаблон и экспорт приходят файлом в чат, импорт — загрузкой в Mini App с отчётом.

public sealed record SendExcelTemplateCommand(Guid UserId) : ICommand<ExcelSendResult>;

public sealed record ExportExcelCommand(Guid UserId) : ICommand<ExcelSendResult>;

public sealed record ImportExcelCommand(Guid UserId, Stream Content) : ICommand<ImportExcelResult>;

public enum ExcelSendResult
{
    Sent,
    UserNotFound,
    Forbidden,

    /// <summary>Файл не доставить: пользователь заблокировал бота.</summary>
    ChatUnavailable,
}

/// <summary>Итог импорта: отчёт, либо причина, по которой файл не принят целиком.</summary>
public sealed record ImportExcelResult(ImportReportDto? Report, string? FileError = null, bool Forbidden = false);

public sealed class SendExcelTemplateCommandHandler(IUserRepository users, IExcelService excel, IBotMessenger messenger)
    : ICommandHandler<SendExcelTemplateCommand, ExcelSendResult>
{
    public const string FileName = "epic-games-template.xlsx";

    public async ValueTask<ExcelSendResult> Handle(SendExcelTemplateCommand command, CancellationToken cancellationToken)
    {
        var user = await users.GetByIdAsync(command.UserId, cancellationToken);
        if (user is null)
        {
            return ExcelSendResult.UserNotFound;
        }

        if (!user.IsApproved)
        {
            return ExcelSendResult.Forbidden;
        }

        return await ExcelDelivery.SendAsync(
            messenger, user, new BotDocument(FileName, excel.CreateTemplate(), BotTexts.ExcelTemplateCaption), cancellationToken);
    }
}

/// <summary>Экспорт коллекции и игнора одним листом с колонкой «Статус» (DESIGN.md §4.5).</summary>
public sealed class ExportExcelCommandHandler(
    IUserRepository users,
    IMiniAppQueries queries,
    IBotSettingsRepository settingsRepository,
    IExcelService excel,
    IBotMessenger messenger,
    TimeProvider time) : ICommandHandler<ExportExcelCommand, ExcelSendResult>
{
    public async ValueTask<ExcelSendResult> Handle(ExportExcelCommand command, CancellationToken cancellationToken)
    {
        var user = await users.GetByIdAsync(command.UserId, cancellationToken);
        if (user is null)
        {
            return ExcelSendResult.UserNotFound;
        }

        if (!user.IsApproved)
        {
            return ExcelSendResult.Forbidden;
        }

        var settings = await settingsRepository.GetAsync(cancellationToken);
        var collection = await queries.GetMyGamesAsync(
            user.Id, UserGameStatus.Collection, MyGamesSort.Title, null, settings.EpicLocale, cancellationToken);
        var ignored = await queries.GetMyGamesAsync(
            user.Id, UserGameStatus.Ignored, MyGamesSort.Title, null, settings.EpicLocale, cancellationToken);

        var rows = collection.Select(game => ToRow(game, ExcelColumns.Collection, settings.TimeZoneId))
            .Concat(ignored.Select(game => ToRow(game, ExcelColumns.Ignored, settings.TimeZoneId)))
            .ToList();

        var date = DisplayTime.ToLocal(time.GetUtcNow().UtcDateTime, settings.TimeZoneId);
        var document = new BotDocument(
            $"epic-games-{date:yyyy-MM-dd}.xlsx",
            excel.CreateExport(rows),
            BotTexts.ExcelExportCaption(collection.Count, ignored.Count));
        return await ExcelDelivery.SendAsync(messenger, user, document, cancellationToken);
    }

    private static ExcelExportRow ToRow(MyGameDto game, string status, string timeZoneId) =>
        new(game.Title, game.StoreUrl, status, DisplayTime.ToLocal(game.AddedAt, timeZoneId));
}

/// <summary>
/// Импорт (DESIGN.md §4.5, §5.2): строка сопоставляется с игрой по slug из ссылки, затем по нормализованному
/// названию; новой игры нет — создаётся. Импорт только добавляет: игры, у которых уже есть статус, и повторы в файле
/// считаются «уже было» и не меняются.
/// </summary>
public sealed class ImportExcelCommandHandler(
    IUserRepository users,
    IGameRepository games,
    IExcelService excel,
    IUnitOfWork unitOfWork,
    TimeProvider time) : ICommandHandler<ImportExcelCommand, ImportExcelResult>
{
    public async ValueTask<ImportExcelResult> Handle(ImportExcelCommand command, CancellationToken cancellationToken)
    {
        var user = await users.GetByIdAsync(command.UserId, cancellationToken);
        if (user is not { IsApproved: true })
        {
            return new ImportExcelResult(null, Forbidden: true);
        }

        var read = excel.ReadImport(command.Content, ExcelLimits.MaxRows);
        if (read.Error is not null)
        {
            return new ImportExcelResult(null, read.Error);
        }

        // Справочник целиком в памяти: тысячи строк сопоставляются без запроса на каждую.
        var catalog = new GameCatalog(await games.GetAllAsync(cancellationToken));
        var now = time.GetUtcNow().UtcDateTime;
        var errors = new List<ImportErrorDto>();
        var added = 0;
        var alreadyHad = 0;

        foreach (var row in read.Rows)
        {
            if (Parse(row) is not { } parsed)
            {
                errors.Add(new ImportErrorDto(row.RowNumber, ParseError(row)));
                continue;
            }

            var game = catalog.Find(parsed.Slug, parsed.NormalizedTitle);
            if (game is null)
            {
                game = Game.FromImport(parsed.Title, parsed.Slug, now);
                games.Add(game);
                catalog.Add(game);
            }
            else if (parsed.Slug is not null)
            {
                game.AttachSlug(parsed.Slug);
                catalog.Add(game);
            }

            if (user.GetGameStatus(game.Id) is not null)
            {
                alreadyHad++;
                continue;
            }

            user.SetGameStatus(game.Id, parsed.Status, GameSource.Import, now);
            added++;
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);
        return new ImportExcelResult(new ImportReportDto(added, alreadyHad, errors.Count, errors));
    }

    private sealed record ParsedRow(string Title, string NormalizedTitle, string? Slug, UserGameStatus Status);

    private static ParsedRow? Parse(ExcelImportRow row)
    {
        var title = row.Title?.Trim() ?? string.Empty;
        var normalized = TitleNormalizer.Normalize(title);
        if (normalized.Length == 0 || title.Length > Game.MaxTitleLength || TryParseStatus(row.Status) is not { } status)
        {
            return null;
        }

        string? slug = null;
        if (!string.IsNullOrWhiteSpace(row.Link))
        {
            if (!EpicStoreLink.TryGetSlug(row.Link, out var found))
            {
                return null;
            }

            slug = found;
        }

        return new ParsedRow(title, normalized, slug, status);
    }

    /// <summary>Причина отказа для строки, которую <see cref="Parse"/> не принял.</summary>
    private static string ParseError(ExcelImportRow row)
    {
        var title = row.Title?.Trim() ?? string.Empty;
        if (title.Length == 0)
        {
            return "Не указано название";
        }

        if (TitleNormalizer.Normalize(title).Length == 0)
        {
            return "В названии нет букв и цифр";
        }

        if (title.Length > Game.MaxTitleLength)
        {
            return $"Название длиннее {Game.MaxTitleLength} символов";
        }

        if (TryParseStatus(row.Status) is null)
        {
            return $"Неизвестный статус «{row.Status?.Trim()}»: ожидается «{ExcelColumns.Collection}» или «{ExcelColumns.Ignored}»";
        }

        return "Ссылка не ведёт на страницу игры в Epic Games Store";
    }

    /// <summary>Пусто — «Коллекция» (по умолчанию). Регистр и лишние пробелы не важны.</summary>
    internal static UserGameStatus? TryParseStatus(string? value) =>
        value?.Trim().ToLowerInvariant() switch
        {
            null or "" or "коллекция" or "в коллекции" or "collection" => UserGameStatus.Collection,
            "игнор" or "игнорировать" or "игнорируется" or "ignored" or "ignore" => UserGameStatus.Ignored,
            _ => null,
        };

    /// <summary>Поиск игры по slug и нормализованному названию; при совпадении названий — самая ранняя запись.</summary>
    private sealed class GameCatalog
    {
        private readonly Dictionary<string, Game> _bySlug = [];
        private readonly Dictionary<string, Game> _byTitle = [];

        public GameCatalog(IEnumerable<Game> games)
        {
            foreach (var game in games)
            {
                Add(game);
            }
        }

        public void Add(Game game)
        {
            if (game.PageSlug is not null)
            {
                _bySlug.TryAdd(game.PageSlug, game);
            }

            _byTitle.TryAdd(game.NormalizedTitle, game);
        }

        public Game? Find(string? slug, string normalizedTitle) =>
            (slug is not null && _bySlug.TryGetValue(slug, out var bySlug) ? bySlug : null)
            ?? _byTitle.GetValueOrDefault(normalizedTitle);
    }
}

internal static class ExcelDelivery
{
    public static async Task<ExcelSendResult> SendAsync(
        IBotMessenger messenger, User user, BotDocument document, CancellationToken cancellationToken)
    {
        try
        {
            await messenger.SendDocumentAsync(user.TelegramId, document, cancellationToken);
            return ExcelSendResult.Sent;
        }
        catch (RecipientUnavailableException)
        {
            return ExcelSendResult.ChatUnavailable;
        }
    }
}
