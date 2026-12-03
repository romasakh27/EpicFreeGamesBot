using System.Security.Claims;
using EpicFreeGamesBot.Application.Excel;
using Mediator;
using Microsoft.AspNetCore.Mvc;

namespace EpicFreeGamesBot.Host.MiniApp;

/// <summary>
/// Excel в Mini App (DESIGN.md §4.5, §7.3): <c>POST /api/excel/template</c> и <c>/export</c> присылают файл в чат (202),
/// <c>POST /api/excel/import</c> принимает .xlsx (multipart, поле <c>file</c>) и возвращает отчёт.
/// </summary>
public static partial class MiniAppEndpoints
{
    /// <summary>Запас на служебные части multipart поверх самого файла.</summary>
    private const long MultipartOverheadBytes = 64 * 1024;

    private static void MapExcel(RouteGroupBuilder api)
    {
        api.MapPost("/excel/template", SendTemplate);
        api.MapPost("/excel/export", Export);
        api.MapPost("/excel/import", Import)
            .WithMetadata(new RequestSizeLimitAttribute(ExcelLimits.MaxFileBytes + MultipartOverheadBytes));
    }

    private static async Task<IResult> SendTemplate(ClaimsPrincipal principal, ISender sender, CancellationToken cancellationToken) =>
        ToResult(await sender.Send(new SendExcelTemplateCommand(UserId(principal)), cancellationToken));

    private static async Task<IResult> Export(ClaimsPrincipal principal, ISender sender, CancellationToken cancellationToken) =>
        ToResult(await sender.Send(new ExportExcelCommand(UserId(principal)), cancellationToken));

    private static async Task<IResult> Import(
        HttpRequest request, ClaimsPrincipal principal, ISender sender, CancellationToken cancellationToken)
    {
        const string tooLarge = "Файл больше 5 МБ.";
        if (!request.HasFormContentType)
        {
            return Invalid("file", "Ожидается файл .xlsx в поле file (multipart/form-data).");
        }

        if (request.ContentLength > ExcelLimits.MaxFileBytes + MultipartOverheadBytes)
        {
            return TypedResults.Problem(tooLarge, statusCode: StatusCodes.Status413PayloadTooLarge);
        }

        var form = await request.ReadFormAsync(cancellationToken);
        var file = form.Files.GetFile("file");
        if (file is null || file.Length == 0)
        {
            return Invalid("file", "Выберите файл .xlsx.");
        }

        if (file.Length > ExcelLimits.MaxFileBytes)
        {
            return TypedResults.Problem(tooLarge, statusCode: StatusCodes.Status413PayloadTooLarge);
        }

        if (!string.Equals(Path.GetExtension(file.FileName), ExcelLimits.FileExtension, StringComparison.OrdinalIgnoreCase))
        {
            return Invalid("file", "Нужен файл .xlsx (Excel 2007 и новее). Старый .xls сохраните заново как .xlsx.");
        }

        // ClosedXML нужен поток с перемоткой — читаем загрузку в память (не больше 5 МБ).
        await using var content = new MemoryStream((int)file.Length);
        await file.CopyToAsync(content, cancellationToken);
        content.Position = 0;

        var result = await sender.Send(new ImportExcelCommand(UserId(principal), content), cancellationToken);
        if (result.Forbidden)
        {
            return TypedResults.Forbid();
        }

        return result.Report is { } report ? TypedResults.Ok(report) : Invalid("file", result.FileError ?? "Файл не принят.");
    }

    private static IResult ToResult(ExcelSendResult result) => result switch
    {
        ExcelSendResult.Sent => TypedResults.Accepted((string?)null),
        ExcelSendResult.UserNotFound or ExcelSendResult.Forbidden => TypedResults.Forbid(),
        ExcelSendResult.ChatUnavailable => TypedResults.Problem(
            "Не удалось отправить файл в чат: похоже, бот заблокирован. Напишите боту /start и попробуйте снова.",
            statusCode: StatusCodes.Status409Conflict),
        _ => throw new ArgumentOutOfRangeException(nameof(result), result, null),
    };
}
