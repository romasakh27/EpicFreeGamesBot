using EpicFreeGamesBot.Infrastructure.Telegram;

namespace EpicFreeGamesBot.UnitTests.Telegram;

public class TelegramInitDataTests
{
    // Фейковый токен только для тестов: подписываем данные тем же алгоритмом, что Telegram.
    private const string BotToken = "123456:TEST-token-for-unit-tests";
    private static readonly TimeSpan MaxAge = TimeSpan.FromHours(24);
    private static readonly DateTimeOffset Now = new(2026, 12, 3, 12, 0, 0, TimeSpan.Zero);

    private static Dictionary<string, string> Fields(DateTimeOffset? authDate = null, string? user = null) => new()
    {
        ["query_id"] = "AAHdF6IQAAAAAN0XohDhrOrc",
        ["user"] = user ?? """{"id":279058397,"first_name":"Рома","last_name":"С","username":"roma","language_code":"ru"}""",
        ["auth_date"] = (authDate ?? Now.AddMinutes(-5)).ToUnixTimeSeconds().ToString(),
        ["signature"] = "some-ed25519-signature",
    };

    [Fact]
    public void Valid_init_data_returns_user()
    {
        var initData = TelegramInitData.Sign(Fields(), BotToken);

        var result = TelegramInitData.Validate(initData, BotToken, Now, MaxAge);

        Assert.True(result.IsValid);
        Assert.Equal(279058397, result.User!.Id);
        Assert.Equal("Рома С", result.User.Name);
        Assert.Equal("roma", result.User.Username);
        Assert.Equal(Now.AddMinutes(-5).ToUnixTimeSeconds(), result.AuthDate!.Value.ToUnixTimeSeconds());
    }

    [Fact]
    public void Field_order_does_not_matter()
    {
        var initData = TelegramInitData.Sign(Fields(), BotToken);
        var reordered = string.Join('&', initData.Split('&').Reverse());

        Assert.True(TelegramInitData.Validate(reordered, BotToken, Now, MaxAge).IsValid);
    }

    [Fact]
    public void Tampered_field_is_rejected()
    {
        var initData = TelegramInitData.Sign(Fields(), BotToken);
        var tampered = initData.Replace("279058397", "111111111", StringComparison.Ordinal);

        Assert.Equal(InitDataError.InvalidSignature, TelegramInitData.Validate(tampered, BotToken, Now, MaxAge).Error);
    }

    [Fact]
    public void Forged_hash_is_rejected()
    {
        var initData = TelegramInitData.Sign(Fields(), BotToken);
        var forged = initData[..initData.IndexOf("hash=", StringComparison.Ordinal)] + "hash=" + new string('a', 64);

        Assert.Equal(InitDataError.InvalidSignature, TelegramInitData.Validate(forged, BotToken, Now, MaxAge).Error);
    }

    [Fact]
    public void Data_signed_with_another_token_is_rejected()
    {
        var initData = TelegramInitData.Sign(Fields(), "654321:another-bot");

        Assert.Equal(InitDataError.InvalidSignature, TelegramInitData.Validate(initData, BotToken, Now, MaxAge).Error);
    }

    [Fact]
    public void Expired_auth_date_is_rejected()
    {
        var initData = TelegramInitData.Sign(Fields(authDate: Now - MaxAge - TimeSpan.FromSeconds(1)), BotToken);

        Assert.Equal(InitDataError.Expired, TelegramInitData.Validate(initData, BotToken, Now, MaxAge).Error);
    }

    [Fact]
    public void Auth_date_far_in_the_future_is_rejected()
    {
        var initData = TelegramInitData.Sign(Fields(authDate: Now.AddHours(1)), BotToken);

        Assert.Equal(InitDataError.Expired, TelegramInitData.Validate(initData, BotToken, Now, MaxAge).Error);
    }

    [Fact]
    public void Small_clock_skew_is_tolerated()
    {
        var initData = TelegramInitData.Sign(Fields(authDate: Now.AddMinutes(1)), BotToken);

        Assert.True(TelegramInitData.Validate(initData, BotToken, Now, MaxAge).IsValid);
    }

    [Fact]
    public void Missing_hash_is_rejected()
    {
        var initData = TelegramInitData.Sign(Fields(), BotToken);
        var withoutHash = initData[..(initData.IndexOf("&hash=", StringComparison.Ordinal))];

        Assert.Equal(InitDataError.MissingHash, TelegramInitData.Validate(withoutHash, BotToken, Now, MaxAge).Error);
    }

    [Fact]
    public void Signed_data_without_user_is_rejected()
    {
        var fields = Fields();
        fields.Remove("user");
        var initData = TelegramInitData.Sign(fields, BotToken);

        Assert.Equal(InitDataError.MissingUser, TelegramInitData.Validate(initData, BotToken, Now, MaxAge).Error);
    }

    [Fact]
    public void Signed_data_with_broken_user_json_is_rejected()
    {
        var initData = TelegramInitData.Sign(Fields(user: "{not json"), BotToken);

        Assert.Equal(InitDataError.MissingUser, TelegramInitData.Validate(initData, BotToken, Now, MaxAge).Error);
    }

    [Fact]
    public void Duplicate_keys_are_rejected()
    {
        var initData = TelegramInitData.Sign(Fields(), BotToken) + "&auth_date=1";

        Assert.Equal(InitDataError.Malformed, TelegramInitData.Validate(initData, BotToken, Now, MaxAge).Error);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("garbage")]
    [InlineData("=value")]
    public void Malformed_input_is_rejected(string? initData) =>
        Assert.Equal(InitDataError.Malformed, TelegramInitData.Validate(initData, BotToken, Now, MaxAge).Error);

    [Fact]
    public void Non_hex_hash_is_rejected_without_exception()
    {
        var initData = TelegramInitData.Sign(Fields(), BotToken);
        var broken = initData[..initData.IndexOf("hash=", StringComparison.Ordinal)] + "hash=zz";

        Assert.Equal(InitDataError.InvalidSignature, TelegramInitData.Validate(broken, BotToken, Now, MaxAge).Error);
    }

    /// <summary>
    /// Сверка с независимой реализацией алгоритма: строка и подпись посчитаны вручную по документации Telegram,
    /// а не через <see cref="TelegramInitData.Sign"/>.
    /// </summary>
    [Fact]
    public void Matches_reference_algorithm()
    {
        const string user = """{"id":42,"first_name":"Test"}""";
        var authDate = Now.AddMinutes(-1).ToUnixTimeSeconds().ToString();
        var dataCheckString = $"auth_date={authDate}\nquery_id=Q1\nuser={user}";
        var secret = System.Security.Cryptography.HMACSHA256.HashData("WebAppData"u8.ToArray(), System.Text.Encoding.UTF8.GetBytes(BotToken));
        var hash = Convert.ToHexStringLower(
            System.Security.Cryptography.HMACSHA256.HashData(secret, System.Text.Encoding.UTF8.GetBytes(dataCheckString)));
        var initData = $"query_id=Q1&user={Uri.EscapeDataString(user)}&auth_date={authDate}&hash={hash}";

        var result = TelegramInitData.Validate(initData, BotToken, Now, MaxAge);

        Assert.True(result.IsValid);
        Assert.Equal(42, result.User!.Id);
    }
}
