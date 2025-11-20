using Microsoft.AspNetCore.Mvc;
using Telegram.Bot;
using Telegram.Bot.Types;

namespace EpicFreeGamesBot.API.Controllers;

[ApiController]
[Route("api/webhook")]
public class TelegramController : ControllerBase
{
    private readonly ITelegramBotClient _botClient;

    public TelegramController(ITelegramBotClient botClient)
    {
        _botClient = botClient;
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
        
        return Ok();
    }
}