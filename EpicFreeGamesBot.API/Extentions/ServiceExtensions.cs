using EpicFreeGamesBot.API.Models;
using Telegram.Bot;

namespace EpicFreeGamesBot.API.Extentions;

public static class ServiceExtensions
{
    public static IServiceCollection AddApiServices(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        SetCorsPolicy(services, configuration);

        ConfigureTelegramBotClient(services, configuration);
        
        return services;
    }
    
    private static void SetCorsPolicy(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddCors(options =>
        {
            options.AddDefaultPolicy(policy =>
            {
                policy.AllowAnyOrigin()
                    .AllowAnyHeader()
                    .AllowAnyMethod();
            });
        });
    }
    
    private static void ConfigureTelegramBotClient(IServiceCollection services, IConfiguration configuration)
    {
        var botToken = configuration.GetSection(nameof(TelegramConstant)).Get<TelegramConstant>()?.BotToken;

        if (string.IsNullOrEmpty(botToken))
        {
            throw new InvalidOperationException("Bot token is not configured.");
        }

        services.AddSingleton<ITelegramBotClient>(new TelegramBotClient(botToken));
    }
}