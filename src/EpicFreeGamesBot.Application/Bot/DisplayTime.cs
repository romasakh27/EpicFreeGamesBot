using System.Globalization;

namespace EpicFreeGamesBot.Application.Bot;

/// <summary>Перевод UTC во время отображения (часовой пояс из настроек, DESIGN.md §8.2).</summary>
public static class DisplayTime
{
    private static readonly CultureInfo Russian = CultureInfo.GetCultureInfo("ru-RU");

    /// <summary>Подпись пояса в сообщениях. Неизвестные пояса показываются своим идентификатором.</summary>
    public static string ZoneLabel(string timeZoneId) =>
        timeZoneId == "Asia/Tashkent" ? "Ташкент" : timeZoneId;

    public static string Format(DateTime utc, string timeZoneId)
    {
        var local = TimeZoneInfo.TryFindSystemTimeZoneById(timeZoneId, out var zone)
            ? TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), zone)
            : utc;

        return local.ToString("dd.MM.yyyy HH:mm", Russian);
    }
}
