using System.Text.RegularExpressions;
using EpicFreeGamesBot.Domain.SeedWork;

namespace EpicFreeGamesBot.Domain.Settings;

/// <summary>
/// Настройки бота, которые меняются на лету (DESIGN.md §8.2). Единственная запись с <see cref="SingletonId"/>.
/// Меняет только Owner из админ-панели; изменение порождает <see cref="SettingsChanged"/>.
/// </summary>
public sealed partial class BotSettings : Entity, IAggregateRoot
{
    public static readonly Guid SingletonId = new("00000000-0000-0000-0000-000000000001");

    public static readonly TimeSpan DefaultEpicCheckInterval = TimeSpan.FromHours(3);

    /// <summary>Чаще не ходим в Epic: раздачи меняются раз в неделю.</summary>
    public static readonly TimeSpan MinEpicCheckInterval = TimeSpan.FromMinutes(15);

    public static readonly TimeSpan MaxEpicCheckInterval = TimeSpan.FromDays(1);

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

    /// <summary>
    /// Проверка новых значений. Ключи — имена полей (<c>epicCheckInterval</c>, <c>epicCountry</c>,
    /// <c>epicLocale</c>, <c>timeZoneId</c>), значения — текст ошибки для админ-панели.
    /// </summary>
    public static IReadOnlyDictionary<string, string> Validate(BotSettingsValues values)
    {
        var errors = new Dictionary<string, string>();

        if (values.EpicCheckInterval < MinEpicCheckInterval || values.EpicCheckInterval > MaxEpicCheckInterval)
        {
            errors["epicCheckInterval"] = "Интервал проверки — от 15 минут до 24 часов.";
        }

        if (!CountryPattern().IsMatch(values.EpicCountry))
        {
            errors["epicCountry"] = "Код страны — две латинские буквы, например UZ.";
        }

        if (!LocalePattern().IsMatch(values.EpicLocale))
        {
            errors["epicLocale"] = "Язык — например ru, en или en-US.";
        }

        if (!IsKnownTimeZone(values.TimeZoneId))
        {
            errors["timeZoneId"] = "Неизвестный часовой пояс. Пример: Asia/Tashkent.";
        }

        return errors;
    }

    /// <summary>Новые значения целиком. Страна приводится к верхнему регистру.</summary>
    /// <returns><c>false</c>, если ничего не изменилось.</returns>
    public bool Update(BotSettingsValues values, DateTime now)
    {
        values = values with
        {
            EpicCountry = values.EpicCountry.Trim().ToUpperInvariant(),
            EpicLocale = values.EpicLocale.Trim(),
            TimeZoneId = values.TimeZoneId.Trim(),
        };

        var errors = Validate(values);
        if (errors.Count > 0)
        {
            throw new DomainException($"Invalid bot settings: {string.Join(", ", errors.Keys)}.");
        }

        if (values == ToValues())
        {
            return false;
        }

        var previousInterval = EpicCheckInterval;
        EpicCheckInterval = values.EpicCheckInterval;
        EpicCountry = values.EpicCountry;
        EpicLocale = values.EpicLocale;
        TimeZoneId = values.TimeZoneId;
        RegistrationOpen = values.RegistrationOpen;
        MaintenanceMode = values.MaintenanceMode;
        UpdatedAt = now;

        AddDomainEvent(new SettingsChanged(previousInterval, EpicCheckInterval));
        return true;
    }

    public BotSettingsValues ToValues() =>
        new(EpicCheckInterval, EpicCountry, EpicLocale, TimeZoneId, RegistrationOpen, MaintenanceMode);

    private static bool IsKnownTimeZone(string id)
    {
        if (string.IsNullOrWhiteSpace(id))
        {
            return false;
        }

        try
        {
            TimeZoneInfo.FindSystemTimeZoneById(id.Trim());
            return true;
        }
        catch (Exception ex) when (ex is TimeZoneNotFoundException or InvalidTimeZoneException)
        {
            return false;
        }
    }

    [GeneratedRegex("^[A-Za-z]{2}$")]
    private static partial Regex CountryPattern();

    [GeneratedRegex("^[a-z]{2}(-[A-Z]{2})?$")]
    private static partial Regex LocalePattern();
}

/// <summary>Значения настроек, которые меняет Owner (DESIGN.md §8.2).</summary>
public sealed record BotSettingsValues(
    TimeSpan EpicCheckInterval,
    string EpicCountry,
    string EpicLocale,
    string TimeZoneId,
    bool RegistrationOpen,
    bool MaintenanceMode);

/// <summary>Настройки изменены: при новом интервале проверка Epic перепланируется (DESIGN.md §7.4).</summary>
public sealed record SettingsChanged(TimeSpan PreviousEpicCheckInterval, TimeSpan EpicCheckInterval) : DomainEventBase
{
    public bool IntervalChanged => PreviousEpicCheckInterval != EpicCheckInterval;
}
