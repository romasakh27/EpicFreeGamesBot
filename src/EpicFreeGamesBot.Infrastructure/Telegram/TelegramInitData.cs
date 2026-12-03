using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace EpicFreeGamesBot.Infrastructure.Telegram;

/// <summary>Пользователь из <c>initData</c> Mini App.</summary>
public sealed record TelegramInitDataUser(long Id, string FirstName, string? LastName, string? Username)
{
    public string Name => string.IsNullOrWhiteSpace(LastName) ? FirstName : $"{FirstName} {LastName}";
}

public enum InitDataError
{
    Malformed,
    MissingHash,
    InvalidSignature,
    MissingAuthDate,
    Expired,
    MissingUser,
}

public sealed record InitDataValidationResult(TelegramInitDataUser? User, DateTimeOffset? AuthDate, InitDataError? Error)
{
    public bool IsValid => Error is null;

    internal static InitDataValidationResult Fail(InitDataError error) => new(null, null, error);
}

/// <summary>
/// Проверка <c>initData</c> Mini App по токену бота (Telegram, «Validating data received via the Mini App»; DESIGN.md §7.3):
/// <list type="number">
/// <item>все пары, кроме <c>hash</c>, сортируются по ключу и склеиваются как <c>key=value</c> через <c>\n</c>;</item>
/// <item><c>secret_key = HMAC_SHA256(key: "WebAppData", data: bot_token)</c>;</item>
/// <item><c>hash</c> должен совпасть с <c>hex(HMAC_SHA256(key: secret_key, data: data_check_string))</c>;</item>
/// <item><c>auth_date</c> не старше <paramref name="maxAge"/>.</item>
/// </list>
/// Строку <c>initData</c> целиком не логировать (DESIGN.md §10).
/// </summary>
public static class TelegramInitData
{
    /// <summary>Допуск на расхождение часов: <c>auth_date</c> чуть «из будущего» не считается подделкой.</summary>
    private static readonly TimeSpan ClockSkew = TimeSpan.FromMinutes(5);

    private static readonly byte[] WebAppDataKey = "WebAppData"u8.ToArray();

    public static InitDataValidationResult Validate(string? initData, string botToken, DateTimeOffset now, TimeSpan maxAge)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(botToken);

        if (string.IsNullOrWhiteSpace(initData) || !TryParse(initData, out var fields))
        {
            return InitDataValidationResult.Fail(InitDataError.Malformed);
        }

        if (!fields.Remove("hash", out var hash) || string.IsNullOrEmpty(hash))
        {
            return InitDataValidationResult.Fail(InitDataError.MissingHash);
        }

        if (!SignatureMatches(fields, hash, botToken))
        {
            return InitDataValidationResult.Fail(InitDataError.InvalidSignature);
        }

        if (!fields.TryGetValue("auth_date", out var authDateValue)
            || !long.TryParse(authDateValue, NumberStyles.None, CultureInfo.InvariantCulture, out var authDateSeconds))
        {
            return InitDataValidationResult.Fail(InitDataError.MissingAuthDate);
        }

        DateTimeOffset authDate;
        try
        {
            authDate = DateTimeOffset.FromUnixTimeSeconds(authDateSeconds);
        }
        catch (ArgumentOutOfRangeException)
        {
            return InitDataValidationResult.Fail(InitDataError.MissingAuthDate);
        }

        if (now - authDate > maxAge || authDate - now > ClockSkew)
        {
            return InitDataValidationResult.Fail(InitDataError.Expired);
        }

        if (!fields.TryGetValue("user", out var userJson) || TryParseUser(userJson) is not { } user)
        {
            return InitDataValidationResult.Fail(InitDataError.MissingUser);
        }

        return new InitDataValidationResult(user, authDate, null);
    }

    /// <summary>Подпись тестовых данных: тот же алгоритм, что у Telegram. Нужна тестам и локальной отладке.</summary>
    public static string Sign(IReadOnlyDictionary<string, string> fields, string botToken)
    {
        var hash = ComputeHash(fields, botToken);
        var pairs = fields
            .Select(pair => $"{Uri.EscapeDataString(pair.Key)}={Uri.EscapeDataString(pair.Value)}")
            .Append($"hash={Convert.ToHexStringLower(hash)}");
        return string.Join('&', pairs);
    }

    private static bool SignatureMatches(IReadOnlyDictionary<string, string> fields, string hash, string botToken)
    {
        byte[] expected;
        try
        {
            expected = Convert.FromHexString(hash);
        }
        catch (FormatException)
        {
            return false;
        }

        return CryptographicOperations.FixedTimeEquals(ComputeHash(fields, botToken), expected);
    }

    private static byte[] ComputeHash(IReadOnlyDictionary<string, string> fields, string botToken)
    {
        var dataCheckString = string.Join(
            '\n',
            fields
                .Where(pair => pair.Key != "hash")
                .OrderBy(pair => pair.Key, StringComparer.Ordinal)
                .Select(pair => $"{pair.Key}={pair.Value}"));

        var secretKey = HMACSHA256.HashData(WebAppDataKey, Encoding.UTF8.GetBytes(botToken));
        return HMACSHA256.HashData(secretKey, Encoding.UTF8.GetBytes(dataCheckString));
    }

    /// <summary>Разбор как query string. Повтор ключа — подозрительно, такие данные отвергаются.</summary>
    private static bool TryParse(string initData, out Dictionary<string, string> fields)
    {
        fields = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var part in initData.Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var separator = part.IndexOf('=', StringComparison.Ordinal);
            if (separator <= 0)
            {
                return false;
            }

            if (!fields.TryAdd(Decode(part[..separator]), Decode(part[(separator + 1)..])))
            {
                return false;
            }
        }

        return fields.Count > 0;
    }

    private static string Decode(string value) => Uri.UnescapeDataString(value.Replace('+', ' '));

    private static TelegramInitDataUser? TryParseUser(string json)
    {
        try
        {
            using var document = JsonDocument.Parse(json);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object
                || !root.TryGetProperty("id", out var id)
                || !id.TryGetInt64(out var telegramId)
                || telegramId <= 0)
            {
                return null;
            }

            return new TelegramInitDataUser(
                telegramId,
                GetString(root, "first_name") ?? string.Empty,
                GetString(root, "last_name"),
                GetString(root, "username"));
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static string? GetString(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
}
