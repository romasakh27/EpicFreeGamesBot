namespace EpicFreeGamesBot.Domain.Settings;

public interface IBotSettingsRepository
{
    /// <summary>Текущие настройки. Запись создаётся при первом старте (инициализация БД).</summary>
    Task<BotSettings> GetAsync(CancellationToken cancellationToken);

    Task<bool> ExistsAsync(CancellationToken cancellationToken);

    void Add(BotSettings settings);
}
