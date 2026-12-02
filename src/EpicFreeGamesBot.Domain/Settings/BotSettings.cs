using EpicFreeGamesBot.Domain.SeedWork;

namespace EpicFreeGamesBot.Domain.Settings;

/// <summary>
/// Настройки бота, которые меняются на лету (DESIGN.md §8.2). Единственная запись с <see cref="SingletonId"/>.
/// Изменение настроек из админ-панели — этап 3.
/// </summary>
public sealed class BotSettings : Entity, IAggregateRoot
{
    public static readonly Guid SingletonId = new("00000000-0000-0000-0000-000000000001");

    public static readonly TimeSpan DefaultEpicCheckInterval = TimeSpan.FromHours(3);

    private BotSettings() { }

    public TimeSpan EpicCheckInterval { get; private set; }

    public string EpicCountry { get; private set; } = null!;

    public string EpicLocale { get; private set; } = null!;

    public string TimeZoneId { get; private set; } = null!;

    public bool RegistrationOpen { get; private set; }

    public bool MaintenanceMode { get; private set; }

    public DateTime UpdatedAt { get; private set; }

    public static BotSettings CreateDefault(DateTime now) => new()
    {
        Id = SingletonId,
        EpicCheckInterval = DefaultEpicCheckInterval,
        EpicCountry = "UZ",
        EpicLocale = "ru",
        TimeZoneId = "Asia/Tashkent",
        RegistrationOpen = true,
        MaintenanceMode = false,
        UpdatedAt = now,
    };
}
