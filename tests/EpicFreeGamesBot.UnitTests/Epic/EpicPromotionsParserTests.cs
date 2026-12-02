using System.Text.Json;
using EpicFreeGamesBot.Infrastructure.Epic;

namespace EpicFreeGamesBot.UnitTests.Epic;

public class EpicPromotionsParserTests
{
    private static readonly DateTime WeekStart = new(2026, 11, 26, 16, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime WeekEnd = new(2026, 12, 3, 16, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void Real_response_yields_only_games_that_are_free_now()
    {
        using var document = JsonDocument.Parse(File.ReadAllText(Path.Combine("Epic", "Fixtures", "free-games-2026-12-02.json")));

        var offers = EpicPromotionsParser.Parse(document);

        // В ответе 14 элементов: скидка 70% (TerraScape), будущая раздача (Strange Antiquities),
        // каталог без акций — всё это не раздачи.
        Assert.Equal(["Bread and Fred", "Firestone - кликер idle онлайн RPG"], offers.Select(o => o.Game.Title).Order());

        var bread = Assert.Single(offers, o => o.Game.Title == "Bread and Fred");
        Assert.Equal("bread-and-fred-1db362", bread.Game.PageSlug);
        Assert.Equal(WeekStart, bread.StartsAt);
        Assert.Equal(WeekEnd, bread.EndsAt);
        Assert.Equal(DateTimeKind.Utc, bread.EndsAt.Kind);
        Assert.False(string.IsNullOrEmpty(bread.Game.ImageUrl));
        Assert.False(string.IsNullOrEmpty(bread.Game.Namespace));
        Assert.False(string.IsNullOrEmpty(bread.Game.Id));
    }

    [Fact]
    public void Active_free_promotion_wins_over_upcoming_discount()
    {
        // Ровно случай, который ломал прототип: текущая акция 100% + будущая скидка 40%.
        var offers = Parse(Element(promotions: Promotions(
            active: [Offer("2026-11-26T16:00:00.000Z", "2026-12-03T16:00:00.000Z", 0)],
            upcoming: [Offer("2026-12-10T16:00:00.000Z", "2027-01-07T16:00:00.000Z", 40)])));

        var offer = Assert.Single(offers);
        Assert.Equal(WeekStart, offer.StartsAt);
        Assert.Equal(WeekEnd, offer.EndsAt);
    }

    [Fact]
    public void Discount_that_is_not_free_is_ignored() =>
        Assert.Empty(Parse(Element(
            discountPrice: 531,
            promotions: Promotions(active: [Offer("2026-11-21T16:00:00.000Z", "2026-12-21T16:00:00.000Z", 70)]))));

    [Fact]
    public void Upcoming_only_giveaway_is_ignored() =>
        Assert.Empty(Parse(Element(
            discountPrice: 809,
            promotions: Promotions(upcoming: [Offer("2026-12-03T16:00:00.000Z", "2026-12-10T16:00:00.000Z", 0)]))));

    [Fact]
    public void Null_promotions_and_missing_fields_are_skipped()
    {
        Assert.Empty(Parse(Element(promotions: "null")));
        Assert.Empty(Parse(Element(title: null)));
    }

    [Fact]
    public void Slug_falls_back_to_catalog_mappings_then_product_slug()
    {
        var fromCatalog = Assert.Single(Parse(Element(offerMappings: "[]", catalogMappings: """[{"pageSlug":"from-catalog"}]""")));
        Assert.Equal("from-catalog", fromCatalog.Game.PageSlug);

        var fromProduct = Assert.Single(Parse(Element(offerMappings: "[]", catalogMappings: "[]", productSlug: "\"some-game/home\"")));
        Assert.Equal("some-game", fromProduct.Game.PageSlug);
    }

    [Fact]
    public void Image_falls_back_when_tall_image_is_missing()
    {
        var offer = Assert.Single(Parse(Element(keyImages: """[{"type":"OfferImageWide","url":"https://img/wide.jpg"}]""")));
        Assert.Equal("https://img/wide.jpg", offer.Game.ImageUrl);

        var noImage = Assert.Single(Parse(Element(keyImages: "[]")));
        Assert.Null(noImage.Game.ImageUrl);
    }

    [Fact]
    public void Unexpected_response_shape_throws() =>
        Assert.Throws<JsonException>(() => EpicPromotionsParser.Parse(JsonDocument.Parse("""{"data":{}}""")));

    private static IReadOnlyList<Application.Abstractions.EpicGiveawayOffer> Parse(string element)
    {
        using var document = JsonDocument.Parse("""{"data":{"Catalog":{"searchStore":{"elements":[""" + element + "]}}}}");
        return EpicPromotionsParser.Parse(document);
    }

    private static string Element(
        string? title = "Game",
        decimal discountPrice = 0,
        string? promotions = null,
        string offerMappings = """[{"pageSlug":"game-slug"}]""",
        string catalogMappings = "[]",
        string productSlug = "null",
        string keyImages = """[{"type":"OfferImageTall","url":"https://img/tall.jpg"}]""")
    {
        promotions ??= Promotions(active: [Offer("2026-11-26T16:00:00.000Z", "2026-12-03T16:00:00.000Z", 0)]);
        var titleJson = title is null ? "null" : JsonSerializer.Serialize(title);
        return $$"""
            {
              "title": {{titleJson}}, "namespace": "ns", "id": "id-1",
              "productSlug": {{productSlug}},
              "offerMappings": {{offerMappings}},
              "catalogNs": { "mappings": {{catalogMappings}} },
              "keyImages": {{keyImages}},
              "price": { "totalPrice": { "discountPrice": {{discountPrice}}, "originalPrice": 999 } },
              "promotions": {{promotions}}
            }
            """;
    }

    private static string Promotions(string[]? active = null, string[]? upcoming = null) =>
        $$"""
        {
          "promotionalOffers": [{ "promotionalOffers": [{{string.Join(",", active ?? [])}}] }],
          "upcomingPromotionalOffers": [{ "promotionalOffers": [{{string.Join(",", upcoming ?? [])}}] }]
        }
        """;

    private static string Offer(string start, string end, int percentage) =>
        $$"""{ "startDate": "{{start}}", "endDate": "{{end}}", "discountSetting": { "discountType": "PERCENTAGE", "discountPercentage": {{percentage}} } }""";
}
