using System.Text.Json;
using EpicFreeGamesBot.API.Models;
using Microsoft.AspNetCore.Mvc;
using Telegram.Bot;
using Telegram.Bot.Types;
using Telegram.Bot.Types.Enums;

namespace EpicFreeGamesBot.API.Controllers;

[ApiController]
[Route("api/webhook")]
public class TelegramController : ControllerBase
{
    private readonly ITelegramBotClient _botClient;
    private readonly HttpClient _httpClient;

    public TelegramController(
        ITelegramBotClient botClient,
        IHttpClientFactory httpClientFactory)
    {
        _botClient = botClient;
        _httpClient = httpClientFactory.CreateClient("EpicGamesApi");
    }

    [HttpPost]
    public async Task<IActionResult> Post([FromBody] Update update)
    {
        var message = update.Message;
        var chatId = message?.Chat.Id;
        if (chatId == null) 
            return BadRequest();
        
        await _botClient.SendMessage(
            chatId.Value,
            $"Привет {message?.Chat.FirstName}.\nДобро пожаловать в бота!");

        await SendMessage(update);
        
        return Ok();
    }
    
    private async Task SendMessage(Update update)
    {
        var message = update.Message;
        var chatId = message?.Chat.Id;
        
        if (chatId == null)
            return;
        
        var response = await _httpClient.GetAsync("freeGamesPromotions?locale=ru&country=UZ&allowCountries=UZ");
        response.EnsureSuccessStatusCode();
        
        var responseJson = await response.Content.ReadAsStringAsync();
        
        using var doc = JsonDocument.Parse(responseJson);
        
        var elements = doc.RootElement
            .GetProperty("data")
            .GetProperty("Catalog")
            .GetProperty("searchStore")
            .GetProperty("elements");
        
        List<JsonElement> freeGames = new();
        
        foreach (var game in elements.EnumerateArray())
        {
            if (game.TryGetProperty("price", out var price) &&
                price.TryGetProperty("totalPrice", out var totalPrice) &&
                totalPrice.TryGetProperty("discountPrice", out var discount))
            {
                if (discount.GetDecimal() == 0)
                    freeGames.Add(game);
            }
        }
    
        // var games = freeGames.Select(game => new GameDTO()
        // {
        //     Title =  game.GetProperty("title").GetString(),
        //     
        //     TallImageUrl = game
        //         .GetProperty("keyImages")
        //         .EnumerateArray()
        //         .FirstOrDefault(img => img.TryGetProperty("type", out var t) && t.GetString() == "OfferImageTall")
        //         .GetProperty("url")
        //         .GetString(),
        //     
        //     PageSlug = game
        //         .GetProperty("offerMappings")[0]
        //         .GetProperty("pageSlug")
        //         .GetString(),
        //     
        //     DiscountPrice = game
        //         .GetProperty("price")
        //         .GetProperty("totalPrice")
        //         .GetProperty("discountPrice")
        //         .GetDecimal(),
        //     
        //     StartDate = game
        //         .GetProperty("promotions")
        //         .GetProperty("promotionalOffers")[0]
        //         .GetProperty("promotionalOffers")[0]
        //         .GetProperty("startDate")
        //         .GetDateTime(),
        //     
        //     EndDate = game
        //         .GetProperty("promotions")
        //         .GetProperty("promotionalOffers")[0]
        //         .GetProperty("promotionalOffers")[0]
        //         .GetProperty("endDate")
        //         .GetDateTime()
        // }).ToList();
        
        var games = freeGames.Select(game =>
        {
            string? pageSlug = null;
            DateTime? startDate = null;
            DateTime? endDate = null;
            var tashkentTimeZone = TimeZoneInfo.FindSystemTimeZoneById("Asia/Tashkent");
        
            // ---------- PageSlug ----------
            if (game.TryGetProperty("offerMappings", out var mappings) &&
                mappings.ValueKind == JsonValueKind.Array &&
                mappings.GetArrayLength() > 0 &&
                mappings[0].TryGetProperty("pageSlug", out var ps))
            {
                pageSlug = ps.GetString();
            }
            else if (game.TryGetProperty("catalogNs", out var ns) &&
                     ns.TryGetProperty("mappings", out var nsMap) &&
                     nsMap.ValueKind == JsonValueKind.Array &&
                     nsMap.GetArrayLength() > 0 &&
                     nsMap[0].TryGetProperty("pageSlug", out var ps2))
            {
                pageSlug = ps2.GetString();
            }
        
            // ---------- StartDate / EndDate ----------
            if (game.TryGetProperty("promotions", out var promotions))
            {
                // список всех массивов, где могут быть скидки
                var promoArrays = new List<JsonElement>();

                if (promotions.TryGetProperty("promotionalOffers", out var active) &&
                    active.ValueKind == JsonValueKind.Array)
                    promoArrays.Add(active);

                if (promotions.TryGetProperty("upcomingPromotionalOffers", out var upcoming) &&
                    upcoming.ValueKind == JsonValueKind.Array)
                    promoArrays.Add(upcoming);

                // ищем discountPercentage == 0
                foreach (var promoGroup in promoArrays)
                {
                    foreach (var container in promoGroup.EnumerateArray())
                    {
                        if (!container.TryGetProperty("promotionalOffers", out var offers))
                            continue;

                        foreach (var offer in offers.EnumerateArray())
                        {
                            if (offer.TryGetProperty("discountSetting", out var ds) &&
                                ds.TryGetProperty("discountPercentage", out var perc) &&
                                perc.GetInt32() == 0)
                            {
                                var startUtc = offer.GetProperty("startDate").GetDateTime();
                                var endUtc = offer.GetProperty("endDate").GetDateTime();

                                // Переводим в Ташкент
                                startDate = TimeZoneInfo.ConvertTimeFromUtc(startUtc, tashkentTimeZone);
                                endDate = TimeZoneInfo.ConvertTimeFromUtc(endUtc, tashkentTimeZone);
                                break; // выходим из всех циклов
                            }
                        }
                    }
                }
            }
        
            return new GameDTO()
            {
                Title = game.GetProperty("title").GetString(),
                
                TallImageUrl = game
                    .GetProperty("keyImages")
                    .EnumerateArray()
                    .FirstOrDefault(img => img.TryGetProperty("type", out var t) && t.GetString() == "OfferImageTall")
                    .GetProperty("url")
                    .GetString(),
        
                PageSlug = pageSlug,
                DiscountPrice = game
                    .GetProperty("price")
                    .GetProperty("totalPrice")
                    .GetProperty("discountPrice")
                    .GetDecimal(),
        
                StartDate = startDate,
                EndDate = endDate
            };
        }).ToList();
        
        foreach (var game in games)
        {
            var messageText1 = $"""
                <b>Title: {game.Title}</b>
                PageSlug: {game.PageSlug}
                DiscountPrice: {game.DiscountPrice}
                StartDate: {game.StartDate}
                EndDate: {game.EndDate}
                """;
            
            await _botClient.SendPhoto(
                chatId.Value,
                game.TallImageUrl!,
                messageText1,
                ParseMode.Html);
        }
    }
}