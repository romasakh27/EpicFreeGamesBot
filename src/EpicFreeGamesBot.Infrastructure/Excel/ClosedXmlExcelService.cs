using ClosedXML.Excel;
using EpicFreeGamesBot.Application.Excel;

namespace EpicFreeGamesBot.Infrastructure.Excel;

/// <summary>Шаблон, чтение импорта и экспорт .xlsx на ClosedXML (DESIGN.md §4.5).</summary>
internal sealed class ClosedXmlExcelService : IExcelService
{
    private const string SheetName = "Игры";

    /// <summary>В скольких первых строках искать заголовок (над таблицей может быть подпись).</summary>
    private const int HeaderSearchRows = 10;

    private const string DateFormat = "dd.mm.yyyy hh:mm";

    private static readonly string[] TitleHeaders = ["название", "название игры", "игра", "title", "name", "game"];

    private static readonly string[] LinkHeaders = ["ссылка на epic", "ссылка", "link", "url", "epic"];

    private static readonly string[] StatusHeaders = ["статус", "status"];

    public byte[] CreateTemplate()
    {
        using var workbook = new XLWorkbook();
        var sheet = workbook.AddWorksheet(SheetName);
        WriteHeader(sheet, [ExcelColumns.Title + "*", ExcelColumns.Link, ExcelColumns.Status]);
        sheet.Column(1).Width = 45;
        sheet.Column(2).Width = 55;
        sheet.Column(3).Width = 14;

        sheet.Range(2, 3, ExcelLimits.MaxRows + 1, 3).CreateDataValidation()
            .List($"\"{ExcelColumns.Collection},{ExcelColumns.Ignored}\"", true);

        var help = workbook.AddWorksheet("Как заполнить");
        string[] lines =
        [
            "Одна игра — одна строка на листе «Игры», первая строка — заголовки, их не меняйте.",
            "Название* — обязательно. По нему игра находится в каталоге бота (без учёта регистра, ™, ® и знаков препинания).",
            "Ссылка на Epic — необязательно, например https://store.epicgames.com/ru/p/<игра>. Со ссылкой игра находится точнее.",
            "Статус — «Коллекция» (если пусто) или «Игнор».",
            $"Не больше {ExcelLimits.MaxRows} строк и {ExcelLimits.MaxFileBytes / 1024 / 1024} МБ, формат .xlsx.",
            "Импорт ничего не перезаписывает: игры, которые уже есть в коллекции или игноре, пропускаются.",
        ];
        for (var i = 0; i < lines.Length; i++)
        {
            help.Cell(i + 1, 1).Value = lines[i];
        }

        help.Column(1).Width = 110;
        return Save(workbook);
    }

    public ExcelReadResult ReadImport(Stream content, int maxRows)
    {
        XLWorkbook workbook;
        try
        {
            workbook = new XLWorkbook(content);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            return ExcelReadResult.Failed("Файл не читается как таблица Excel. Нужен формат .xlsx (Excel 2007 и новее).");
        }

        using (workbook)
        {
            var sheet = workbook.Worksheets.FirstOrDefault();
            var lastRow = sheet?.LastRowUsed()?.RowNumber() ?? 0;
            if (sheet is null || lastRow == 0)
            {
                return ExcelReadResult.Failed("В файле нет данных.");
            }

            if (FindHeader(sheet, lastRow) is not { } header)
            {
                return ExcelReadResult.Failed(
                    $"Не найдена колонка «{ExcelColumns.Title}»: первая строка таблицы должна содержать заголовки, как в шаблоне.");
            }

            var rows = new List<ExcelImportRow>();
            for (var number = header.Row + 1; number <= lastRow; number++)
            {
                var titleCell = sheet.Cell(number, header.Title);
                var title = Text(titleCell);
                var link = header.Link is { } linkColumn ? Text(sheet.Cell(number, linkColumn)) ?? Hyperlink(sheet.Cell(number, linkColumn)) : null;
                var status = header.Status is { } statusColumn ? Text(sheet.Cell(number, statusColumn)) : null;

                // Ссылка на магазин часто прячется в самом названии — берём её, если отдельной нет.
                link ??= Hyperlink(titleCell);

                if (title is null && link is null && status is null)
                {
                    continue;
                }

                if (rows.Count == maxRows)
                {
                    return ExcelReadResult.Failed($"В файле больше {maxRows} строк. Разделите его на несколько.");
                }

                rows.Add(new ExcelImportRow(number, title, link, status));
            }

            return new ExcelReadResult(rows, null);
        }
    }

    public byte[] CreateExport(IReadOnlyList<ExcelExportRow> rows)
    {
        using var workbook = new XLWorkbook();
        var sheet = workbook.AddWorksheet(SheetName);
        WriteHeader(sheet, [ExcelColumns.Title, ExcelColumns.Link, ExcelColumns.Status, ExcelColumns.AddedAt]);

        for (var i = 0; i < rows.Count; i++)
        {
            var row = rows[i];
            var number = i + 2;
            sheet.Cell(number, 1).Value = row.Title;
            if (row.Link is not null)
            {
                var link = sheet.Cell(number, 2);
                link.Value = row.Link;
                link.SetHyperlink(new XLHyperlink(new Uri(row.Link)));
            }

            sheet.Cell(number, 3).Value = row.Status;
            var addedAt = sheet.Cell(number, 4);
            addedAt.Value = row.AddedAt;
            addedAt.Style.DateFormat.Format = DateFormat;
        }

        sheet.Column(1).Width = 45;
        sheet.Column(2).Width = 55;
        sheet.Column(3).Width = 14;
        sheet.Column(4).Width = 18;
        if (rows.Count > 0)
        {
            sheet.Range(1, 1, rows.Count + 1, 4).SetAutoFilter();
        }

        return Save(workbook);
    }

    private sealed record HeaderMap(int Row, int Title, int? Link, int? Status);

    private static HeaderMap? FindHeader(IXLWorksheet sheet, int lastRow)
    {
        for (var row = 1; row <= Math.Min(lastRow, HeaderSearchRows); row++)
        {
            int? title = null, link = null, status = null;
            foreach (var cell in sheet.Row(row).CellsUsed())
            {
                var name = HeaderName(cell);
                var column = cell.Address.ColumnNumber;
                if (title is null && TitleHeaders.Contains(name))
                {
                    title = column;
                }
                else if (link is null && (LinkHeaders.Contains(name) || name.StartsWith("ссылка", StringComparison.Ordinal)))
                {
                    link = column;
                }
                else if (status is null && StatusHeaders.Contains(name))
                {
                    status = column;
                }
            }

            if (title is { } titleColumn)
            {
                return new HeaderMap(row, titleColumn, link, status);
            }
        }

        return null;
    }

    private static string HeaderName(IXLCell cell) =>
        string.Join(' ', cell.GetFormattedString().Replace("*", string.Empty, StringComparison.Ordinal)
            .Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)).ToLowerInvariant();

    private static string? Text(IXLCell cell)
    {
        var text = cell.GetFormattedString().Trim();
        return text.Length == 0 ? null : text;
    }

    private static string? Hyperlink(IXLCell cell) =>
        cell.HasHyperlink && cell.GetHyperlink().ExternalAddress is { } address ? address.ToString() : null;

    private static void WriteHeader(IXLWorksheet sheet, string[] titles)
    {
        for (var i = 0; i < titles.Length; i++)
        {
            sheet.Cell(1, i + 1).Value = titles[i];
        }

        var header = sheet.Range(1, 1, 1, titles.Length);
        header.Style.Font.Bold = true;
        header.Style.Fill.BackgroundColor = XLColor.FromHtml("#E8EEF7");
        sheet.SheetView.FreezeRows(1);
    }

    private static byte[] Save(XLWorkbook workbook)
    {
        using var stream = new MemoryStream();
        workbook.SaveAs(stream);
        return stream.ToArray();
    }
}
