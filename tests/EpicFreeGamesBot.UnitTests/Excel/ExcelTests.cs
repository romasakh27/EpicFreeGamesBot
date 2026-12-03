using ClosedXML.Excel;
using EpicFreeGamesBot.Application.Excel;
using EpicFreeGamesBot.Domain.Games;
using EpicFreeGamesBot.Domain.SeedWork;
using EpicFreeGamesBot.Domain.Users;
using EpicFreeGamesBot.Infrastructure.Excel;

namespace EpicFreeGamesBot.UnitTests.Excel;

public class EpicStoreLinkTests
{
    [Theory]
    [InlineData("https://store.epicgames.com/ru/p/hades", "hades")]
    [InlineData("https://store.epicgames.com/en-US/p/death-stranding-director-s-cut?lang=en", "death-stranding-director-s-cut")]
    [InlineData("store.epicgames.com/p/Control", "control")]
    [InlineData("https://www.epicgames.com/store/ru/product/celeste/home", "celeste")]
    [InlineData("  http://store.epicgames.com/ru/p/fez/  ", "fez")]
    public void Slug_is_taken_from_store_links(string link, string slug)
    {
        Assert.True(EpicStoreLink.TryGetSlug(link, out var actual));
        Assert.Equal(slug, actual);
    }

    [Theory]
    [InlineData("")]
    [InlineData("hades")]
    [InlineData("https://store.steampowered.com/app/1145360/Hades/")]
    [InlineData("https://notepicgames.com/ru/p/hades")]
    [InlineData("https://store.epicgames.com/ru/")]
    [InlineData("ftp://store.epicgames.com/ru/p/hades")]
    public void Other_links_are_rejected(string link) => Assert.False(EpicStoreLink.TryGetSlug(link, out _));
}

public class ExcelImportRulesTests
{
    [Theory]
    [InlineData(null, "Collection")]
    [InlineData("", "Collection")]
    [InlineData(" коллекция ", "Collection")]
    [InlineData("Игнор", "Ignored")]
    [InlineData("ИГНОРИРОВАТЬ", "Ignored")]
    [InlineData("ignored", "Ignored")]
    public void Status_values_are_lenient(string? value, string expected) =>
        Assert.Equal(Enum.Parse<UserGameStatus>(expected), ImportExcelCommandHandler.TryParseStatus(value));

    [Fact]
    public void Unknown_status_is_rejected() => Assert.Null(ImportExcelCommandHandler.TryParseStatus("Куплено"));

    [Fact]
    public void Imported_game_keeps_slug_and_never_overwrites_epic_slug()
    {
        var now = DateTime.UtcNow;
        var imported = Game.FromImport("  Hades™ ", " HADES ", now);
        Assert.Equal("Hades™", imported.Title);
        Assert.Equal("hades", imported.NormalizedTitle);
        Assert.Equal("hades", imported.PageSlug);
        Assert.False(imported.HasEpicId);

        var fromEpic = Game.FromEpic(new EpicGameData("Control", "ns", "id", "control", null), now);
        fromEpic.AttachSlug("other");
        Assert.Equal("control", fromEpic.PageSlug);

        Assert.Throws<DomainException>(() => Game.FromImport("™ ®", null, now));
    }
}

public class ClosedXmlExcelServiceTests
{
    private readonly ClosedXmlExcelService _excel = new();

    [Fact]
    public void Template_has_headers_and_reads_back_as_empty_import()
    {
        var template = _excel.CreateTemplate();

        using (var workbook = new XLWorkbook(new MemoryStream(template)))
        {
            var sheet = workbook.Worksheet(1);
            Assert.Equal("Название*", sheet.Cell(1, 1).GetString());
            Assert.Equal(ExcelColumns.Link, sheet.Cell(1, 2).GetString());
            Assert.Equal(ExcelColumns.Status, sheet.Cell(1, 3).GetString());
            Assert.Equal(2, workbook.Worksheets.Count);
        }

        var read = _excel.ReadImport(new MemoryStream(template), ExcelLimits.MaxRows);
        Assert.Null(read.Error);
        Assert.Empty(read.Rows);
    }

    [Fact]
    public void Import_finds_columns_by_headers_skips_empty_rows_and_uses_title_hyperlinks()
    {
        var file = Workbook(sheet =>
        {
            sheet.Cell(1, 1).Value = "Мои игры из Epic";      // подпись над таблицей
            sheet.Cell(2, 1).Value = "Статус";                 // колонки в другом порядке
            sheet.Cell(2, 2).Value = "  НАЗВАНИЕ * ";
            sheet.Cell(2, 3).Value = "Ссылка";
            sheet.Cell(3, 1).Value = "Игнор";
            sheet.Cell(3, 2).Value = "Hades";
            sheet.Cell(3, 3).Value = "https://store.epicgames.com/ru/p/hades";
            sheet.Cell(5, 2).Value = "Control";                // строка 4 пустая
            sheet.Cell(5, 2).SetHyperlink(new XLHyperlink(new Uri("https://store.epicgames.com/ru/p/control")));
            sheet.Cell(6, 2).Value = 1984;                     // число — тоже название
        });

        var read = _excel.ReadImport(file, ExcelLimits.MaxRows);

        Assert.Null(read.Error);
        Assert.Equal(
            [
                new ExcelImportRow(3, "Hades", "https://store.epicgames.com/ru/p/hades", "Игнор"),
                new ExcelImportRow(5, "Control", "https://store.epicgames.com/ru/p/control", null),
                new ExcelImportRow(6, "1984", null, null),
            ],
            read.Rows);
    }

    [Fact]
    public void Import_rejects_files_without_title_column_too_many_rows_or_not_xlsx()
    {
        var noTitle = Workbook(sheet =>
        {
            sheet.Cell(1, 1).Value = "Игра на английском";
            sheet.Cell(2, 1).Value = "Hades";
        });
        Assert.Contains("Название", _excel.ReadImport(noTitle, ExcelLimits.MaxRows).Error);

        var tooMany = Workbook(sheet =>
        {
            sheet.Cell(1, 1).Value = "Название";
            for (var row = 2; row <= 5; row++)
            {
                sheet.Cell(row, 1).Value = $"Game {row}";
            }
        });
        Assert.Contains("больше 3 строк", _excel.ReadImport(tooMany, maxRows: 3).Error);

        Assert.Contains(".xlsx", _excel.ReadImport(new MemoryStream("not excel"u8.ToArray()), ExcelLimits.MaxRows).Error);
        Assert.Equal("В файле нет данных.", _excel.ReadImport(Workbook(_ => { }), ExcelLimits.MaxRows).Error);
    }

    [Fact]
    public void Export_writes_one_sheet_with_status_column_and_dates()
    {
        var addedAt = new DateTime(2026, 12, 3, 15, 30, 0);
        var export = _excel.CreateExport(
        [
            new ExcelExportRow("Hades", "https://store.epicgames.com/ru/p/hades", ExcelColumns.Collection, addedAt),
            new ExcelExportRow("Imported", null, ExcelColumns.Ignored, addedAt.AddDays(-1)),
        ]);

        using var workbook = new XLWorkbook(new MemoryStream(export));
        var sheet = Assert.Single(workbook.Worksheets);
        Assert.Equal(
            [ExcelColumns.Title, ExcelColumns.Link, ExcelColumns.Status, ExcelColumns.AddedAt],
            Enumerable.Range(1, 4).Select(column => sheet.Cell(1, column).GetString()));
        Assert.Equal("Hades", sheet.Cell(2, 1).GetString());
        Assert.True(sheet.Cell(2, 2).HasHyperlink);
        Assert.Equal(ExcelColumns.Ignored, sheet.Cell(3, 3).GetString());
        Assert.Equal(addedAt, sheet.Cell(2, 4).GetDateTime());

        // Экспорт читается импортом без потерь.
        var read = _excel.ReadImport(new MemoryStream(export), ExcelLimits.MaxRows);
        Assert.Equal(["Hades", "Imported"], read.Rows.Select(row => row.Title));
        Assert.Equal([ExcelColumns.Collection, ExcelColumns.Ignored], read.Rows.Select(row => row.Status));
    }

    private static MemoryStream Workbook(Action<IXLWorksheet> fill)
    {
        using var workbook = new XLWorkbook();
        fill(workbook.AddWorksheet("Лист1"));
        var stream = new MemoryStream();
        workbook.SaveAs(stream);
        stream.Position = 0;
        return stream;
    }
}
