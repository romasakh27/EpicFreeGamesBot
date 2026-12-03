namespace EpicFreeGamesBot.Application.Excel;

/// <summary>
/// Slug игры из ссылки на Epic Games Store (DESIGN.md §5.2, п. 4): по нему импорт ищет игру раньше, чем по названию.
/// Поддерживаются <c>store.epicgames.com/&lt;язык&gt;/p/&lt;slug&gt;</c> и старый
/// <c>www.epicgames.com/store/&lt;язык&gt;/product/&lt;slug&gt;/home</c>; адрес без схемы тоже подходит.
/// </summary>
public static class EpicStoreLink
{
    public static bool TryGetSlug(string? link, out string slug)
    {
        slug = string.Empty;
        if (string.IsNullOrWhiteSpace(link))
        {
            return false;
        }

        var text = link.Trim();
        if (!text.Contains("://", StringComparison.Ordinal))
        {
            text = "https://" + text;
        }

        if (!Uri.TryCreate(text, UriKind.Absolute, out var uri)
            || (uri.Scheme != Uri.UriSchemeHttps && uri.Scheme != Uri.UriSchemeHttp)
            || !IsEpicHost(uri.Host))
        {
            return false;
        }

        var segments = uri.AbsolutePath.Split('/', StringSplitOptions.RemoveEmptyEntries);
        for (var i = 0; i < segments.Length - 1; i++)
        {
            if (segments[i] is "p" or "product")
            {
                var candidate = Uri.UnescapeDataString(segments[i + 1]).Trim().ToLowerInvariant();
                if (candidate.Length > 0)
                {
                    slug = candidate;
                    return true;
                }
            }
        }

        return false;
    }

    private static bool IsEpicHost(string host) =>
        host.Equals("epicgames.com", StringComparison.OrdinalIgnoreCase)
        || host.EndsWith(".epicgames.com", StringComparison.OrdinalIgnoreCase);
}
