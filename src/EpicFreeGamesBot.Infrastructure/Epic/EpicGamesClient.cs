using System.Text.Json;
using EpicFreeGamesBot.Application.Abstractions;

namespace EpicFreeGamesBot.Infrastructure.Epic;

/// <summary>HTTP-клиент публичного эндпоинта раздач Epic (без авторизации).</summary>
internal sealed class EpicGamesClient(HttpClient httpClient) : IEpicGamesClient
{
    public static readonly Uri BaseAddress = new("https://store-site-backend-static-ipv4.ak.epicgames.com/");

    public async Task<IReadOnlyList<EpicGiveawayOffer>> GetCurrentGiveawaysAsync(
        string country,
        string locale,
        CancellationToken cancellationToken)
    {
        var query = $"freeGamesPromotions?locale={Uri.EscapeDataString(locale)}" +
                    $"&country={Uri.EscapeDataString(country)}&allowCountries={Uri.EscapeDataString(country)}";

        using var response = await httpClient.GetAsync(query, cancellationToken);
        response.EnsureSuccessStatusCode();

        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
        using var document = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken);
        return EpicPromotionsParser.Parse(document);
    }
}
