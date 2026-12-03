namespace EpicFreeGamesBot.Infrastructure.Telegram;

/// <summary>
/// Секция <c>MiniApp</c>. <see cref="Url"/> — адрес фронта на GitHub Pages: из него берётся origin для CORS,
/// и на него ведёт кнопка меню бота (DESIGN.md §4.1, §7.3). В проде — переменная <c>MiniApp__Url</c>
/// (compose берёт её из <c>MINIAPP_URL</c>), локально — user-secrets. Пусто — Mini App выключен:
/// API отвечает, но браузер с чужого origin к нему не пустит, кнопка меню не выставляется.
/// </summary>
public sealed class MiniAppOptions
{
    public const string SectionName = "MiniApp";

    public string? Url { get; set; }

    /// <summary>Абсолютный https-адрес или <c>null</c>, если не задан или задан с ошибкой.</summary>
    public Uri? GetUri() =>
        Uri.TryCreate(Url?.Trim(), UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps ? uri : null;

    /// <summary>Origin для CORS: схема и хост без пути, например <c>https://user.github.io</c>.</summary>
    public string? GetOrigin() => GetUri()?.GetLeftPart(UriPartial.Authority);
}
