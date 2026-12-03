namespace EpicFreeGamesBot.Application.Excel;

/// <summary>Ограничения импорта (DESIGN.md §4.5).</summary>
public static class ExcelLimits
{
    public const long MaxFileBytes = 5 * 1024 * 1024;

    public const int MaxRows = 5000;

    public const string FileExtension = ".xlsx";
}

/// <summary>Названия колонок и значения статуса в файлах — общие для шаблона, импорта и экспорта.</summary>
public static class ExcelColumns
{
    public const string Title = "Название";

    public const string Link = "Ссылка на Epic";

    public const string Status = "Статус";

    public const string AddedAt = "Дата добавления";

    public const string Collection = "Коллекция";

    public const string Ignored = "Игнор";
}

/// <summary>Строка файла импорта как есть: номер строки в Excel и сырые значения ячеек.</summary>
public sealed record ExcelImportRow(int RowNumber, string? Title, string? Link, string? Status);

/// <summary>Результат чтения файла: строки или причина, по которой файл не прочитан целиком.</summary>
public sealed record ExcelReadResult(IReadOnlyList<ExcelImportRow> Rows, string? Error)
{
    public static ExcelReadResult Failed(string error) => new([], error);
}

/// <summary>Строка экспорта: дата уже в часовом поясе бота.</summary>
public sealed record ExcelExportRow(string Title, string? Link, string Status, DateTime AddedAt);

/// <summary>Работа с .xlsx (DESIGN.md §4.5). Реализация — ClosedXML в Infrastructure.</summary>
public interface IExcelService
{
    byte[] CreateTemplate();

    /// <summary>Читает первый лист: колонки ищутся по заголовкам в первой строке, пустые строки пропускаются.</summary>
    ExcelReadResult ReadImport(Stream content, int maxRows);

    byte[] CreateExport(IReadOnlyList<ExcelExportRow> rows);
}

/// <summary>Ошибка в строке импорта: номер строки в Excel и причина.</summary>
public sealed record ImportErrorDto(int Row, string Reason);

/// <summary>Отчёт импорта: «Добавлено N, уже было M, ошибок K» и список ошибок.</summary>
public sealed record ImportReportDto(int Added, int AlreadyHad, int Failed, IReadOnlyList<ImportErrorDto> Errors);
