using System.Text.Json;
using EpicFreeGamesBot.Application.Abstractions;
using EpicFreeGamesBot.Domain.Games;

namespace EpicFreeGamesBot.Infrastructure.Epic;

/// <summary>
/// Разбор ответа <c>freeGamesPromotions</c> (DESIGN.md §5.1, docs/kb/epic-api.md).
/// Раздача — элемент с <b>активной</b> акцией (<c>promotions.promotionalOffers</c>) со скидкой 100%
/// (<c>discountPercentage == 0</c>); цена со скидкой, если она есть, должна быть 0.
/// Разбор терпим к пропускам: элемент без нужных полей пропускается. Изменение общей структуры ответа —
/// исключение, чтобы проверка считалась неуспешной.
/// </summary>
internal static class EpicPromotionsParser
{
    private static readonly string[] ImagePreference =
        ["OfferImageTall", "Thumbnail", "DieselStoreFrontTall", "OfferImageWide", "DieselStoreFrontWide"];

    public static IReadOnlyList<EpicGiveawayOffer> Parse(JsonDocument document)
    {
        var elements = GetPath(document.RootElement, "data", "Catalog", "searchStore", "elements");
        if (elements is not { ValueKind: JsonValueKind.Array } array)
        {
            throw new JsonException("Unexpected Epic response: data.Catalog.searchStore.elements is missing.");
        }

        var result = new List<EpicGiveawayOffer>();
        foreach (var element in array.EnumerateArray())
        {
            var offer = TryParseElement(element);
            if (offer is not null && !result.Exists(existing => SameGame(existing, offer)))
            {
                result.Add(offer);
            }
        }

        return result;
    }

    private static EpicGiveawayOffer? TryParseElement(JsonElement element)
    {
        var title = GetString(element, "title");
        var epicNamespace = GetString(element, "namespace");
        var id = GetString(element, "id");
        if (title is null || epicNamespace is null || id is null)
        {
            return null;
        }

        if (!IsFreeNow(element) || FindActiveFreePromotion(element) is not { } promotion)
        {
            return null;
        }

        var (startsAt, endsAt) = promotion;
        var game = new EpicGameData(title.Trim(), epicNamespace, id, FindPageSlug(element), FindImageUrl(element));
        return new EpicGiveawayOffer(game, startsAt, endsAt);
    }

    /// <summary>Дополнительная проверка по цене: если цена со скидкой указана, она должна быть 0.</summary>
    private static bool IsFreeNow(JsonElement element) =>
        GetPath(element, "price", "totalPrice", "discountPrice") is not { ValueKind: JsonValueKind.Number } price
        || price.GetDecimal() == 0;

    /// <summary>Первая активная акция со 100% скидкой. Перебор прерывается при первом совпадении.</summary>
    private static (DateTime StartsAt, DateTime EndsAt)? FindActiveFreePromotion(JsonElement element)
    {
        if (GetPath(element, "promotions", "promotionalOffers") is not { ValueKind: JsonValueKind.Array } groups)
        {
            return null;
        }

        foreach (var group in groups.EnumerateArray())
        {
            if (GetPath(group, "promotionalOffers") is not { ValueKind: JsonValueKind.Array } offers)
            {
                continue;
            }

            foreach (var offer in offers.EnumerateArray())
            {
                if (GetPath(offer, "discountSetting", "discountPercentage") is { ValueKind: JsonValueKind.Number } percentage
                    && percentage.GetDecimal() == 0
                    && TryGetUtc(offer, "startDate", out var startsAt)
                    && TryGetUtc(offer, "endDate", out var endsAt)
                    && endsAt > startsAt)
                {
                    return (startsAt, endsAt);
                }
            }
        }

        return null;
    }

    /// <summary>Slug страницы: offerMappings, затем catalogNs.mappings, затем productSlug (без «/home»).</summary>
    private static string? FindPageSlug(JsonElement element) =>
        FirstMappingSlug(GetPath(element, "offerMappings"))
        ?? FirstMappingSlug(GetPath(element, "catalogNs", "mappings"))
        ?? NormalizeProductSlug(GetString(element, "productSlug"));

    private static string? FirstMappingSlug(JsonElement? mappings)
    {
        if (mappings is not { ValueKind: JsonValueKind.Array } array)
        {
            return null;
        }

        foreach (var mapping in array.EnumerateArray())
        {
            var slug = GetString(mapping, "pageSlug");
            if (!string.IsNullOrWhiteSpace(slug))
            {
                return slug;
            }
        }

        return null;
    }

    private static string? NormalizeProductSlug(string? slug)
    {
        if (string.IsNullOrWhiteSpace(slug))
        {
            return null;
        }

        var trimmed = slug.EndsWith("/home", StringComparison.Ordinal) ? slug[..^"/home".Length] : slug;
        return trimmed.Length == 0 ? null : trimmed;
    }

    private static string? FindImageUrl(JsonElement element)
    {
        if (GetPath(element, "keyImages") is not { ValueKind: JsonValueKind.Array } images)
        {
            return null;
        }

        var candidates = images.EnumerateArray()
            .Select(image => (Type: GetString(image, "type"), Url: GetString(image, "url")))
            .Where(image => !string.IsNullOrWhiteSpace(image.Url))
            .ToList();

        foreach (var type in ImagePreference)
        {
            var match = candidates.FirstOrDefault(image => image.Type == type);
            if (match.Url is not null)
            {
                return match.Url;
            }
        }

        return candidates.FirstOrDefault().Url;
    }

    private static bool SameGame(EpicGiveawayOffer left, EpicGiveawayOffer right) =>
        left.Game.Namespace == right.Game.Namespace && left.Game.Id == right.Game.Id;

    private static bool TryGetUtc(JsonElement element, string property, out DateTime value)
    {
        value = default;
        if (GetPath(element, property) is not { ValueKind: JsonValueKind.String } raw
            || !raw.TryGetDateTimeOffset(out var parsed))
        {
            return false;
        }

        value = parsed.UtcDateTime;
        return true;
    }

    private static string? GetString(JsonElement element, string property) =>
        GetPath(element, property) is { ValueKind: JsonValueKind.String } value && value.GetString() is { Length: > 0 } text
            ? text
            : null;

    private static JsonElement? GetPath(JsonElement element, params string[] path)
    {
        var current = element;
        foreach (var segment in path)
        {
            if (current.ValueKind != JsonValueKind.Object || !current.TryGetProperty(segment, out current))
            {
                return null;
            }
        }

        return current;
    }
}
