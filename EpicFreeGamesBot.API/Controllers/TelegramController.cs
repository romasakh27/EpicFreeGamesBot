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
    
        var games = freeGames.Select(game => new GameDTO()
        {
            Title =  game.GetProperty("title").GetString(),
            
            TallImageUrl = game
                .GetProperty("keyImages")
                .EnumerateArray()
                .FirstOrDefault(img => img.TryGetProperty("type", out var t) && t.GetString() == "OfferImageTall")
                .GetProperty("url")
                .GetString(),
            
            // PageSlug = game
            //     .GetProperty("offerMappings")[0]
            //     .GetProperty("pageSlug")
            //     .GetString(),
            
            DiscountPrice = game
                .GetProperty("price")
                .GetProperty("totalPrice")
                .GetProperty("discountPrice")
                .GetDecimal(),
            
            // StartDate = game
            //     .GetProperty("promotions")
            //     .GetProperty("promotionalOffers")[0]
            //     .GetProperty("promotionalOffers")[0]
            //     .GetProperty("startDate")
            //     .GetDateTime(),
            //
            // EndDate = game
            //     .GetProperty("promotions")
            //     .GetProperty("promotionalOffers")[0]
            //     .GetProperty("promotionalOffers")[0]
            //     .GetProperty("endDate")
            //     .GetDateTime()
        }).ToList();
        
        foreach (var game in games)
        {
            var messageText1 = $"""
                *Title: {game.Title}*
                PageSlug: {game.PageSlug}
                DiscountPrice: {game.DiscountPrice}
                StartDate: {game.StartDate}\
                EndDate: {game.EndDate}
                """;
            
            await _botClient.SendPhoto(
                chatId.Value,
                game.TallImageUrl!,
                messageText1,
                ParseMode.MarkdownV2);
        }
    }
}