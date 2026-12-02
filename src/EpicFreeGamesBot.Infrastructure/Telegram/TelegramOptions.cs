namespace EpicFreeGamesBot.Infrastructure.Telegram;

/// <summary>
/// Секция <c>Telegram</c>. Токен — секрет: в проде из переменной <c>Telegram__BotToken</c> (compose берёт её
/// из <c>TELEGRAM_BOT_TOKEN</c> в .env), локально — из user-secrets. Без токена бот выключен,
/// остальное приложение работает (проверка Epic, health-эндпоинты).
/// </summary>
public sealed class TelegramOptions
{
    public const string SectionName = "Telegram";

    public string? BotToken { get; set; }

    public bool IsConfigured => !string.IsNullOrWhiteSpace(BotToken);
}
