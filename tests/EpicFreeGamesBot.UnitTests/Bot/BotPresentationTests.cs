using System.Text;
using EpicFreeGamesBot.Application.Bot;
using EpicFreeGamesBot.Application.Owner;
using EpicFreeGamesBot.Domain.Games;
using EpicFreeGamesBot.Domain.Giveaways;
using EpicFreeGamesBot.Domain.Settings;
using EpicFreeGamesBot.Domain.Users;

namespace EpicFreeGamesBot.UnitTests.Bot;

public class CallbackDataTests
{
    [Theory]
    [InlineData(ButtonAction.AddToCollection)]
    [InlineData(ButtonAction.Ignore)]
    [InlineData(ButtonAction.ClearStatus)]
    [InlineData(ButtonAction.Approve)]
    [InlineData(ButtonAction.Reject)]
    public void Round_trip_fits_telegram_limit(ButtonAction action)
    {
        var id = Guid.CreateVersion7();

        var data = CallbackData.Build(action, id);

        Assert.True(Encoding.UTF8.GetByteCount(data) <= 64);
        Assert.True(CallbackData.TryParse(data, out var parsedAction, out var parsedId));
        Assert.Equal(action, parsedAction);
        Assert.Equal(id, parsedId);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("zz:123")]
    [InlineData("c:not-a-guid")]
    [InlineData("c")]
    public void Invalid_data_is_rejected(string? data) =>
        Assert.False(CallbackData.TryParse(data, out _, out _));

    [Fact]
    public void Noop_is_recognized()
    {
        Assert.True(CallbackData.TryParse(CallbackData.Noop, out var action, out _));
        Assert.Equal(ButtonAction.Noop, action);
    }
}

public class GiveawayMessageFormatterTests
{
    private static readonly DateTime Now = new(2026, 12, 2, 10, 0, 0, DateTimeKind.Utc);
    private static readonly BotSettings Settings = BotSettings.CreateDefault(Now);

    [Fact]
    public void Message_has_escaped_title_tashkent_time_link_and_buttons()
    {
        var game = Game.FromEpic(new EpicGameData("Tom & Jerry <Deluxe>", "ns", "id", "tom-jerry", "https://img/p.jpg"), Now);
        var giveaway = Giveaway.Detect(game.Id, Now, new DateTime(2026, 12, 3, 16, 0, 0, DateTimeKind.Utc), Now);

        var message = GiveawayMessageFormatter.Format(game, giveaway, Settings, status: null, withButtons: true);

        Assert.Contains("Tom &amp; Jerry &lt;Deluxe&gt;", message.Html);
        Assert.Contains("03.12.2026 21:00", message.Html); // UTC+5
        Assert.Contains("(Ташкент)", message.Html);
        Assert.Contains("https://store.epicgames.com/ru/p/tom-jerry", message.Html);
        Assert.Equal("https://img/p.jpg", message.PhotoUrl);

        var buttons = Assert.Single(message.Buttons!);
        Assert.Equal(["➕ В коллекцию", "🚫 Игнорировать"], buttons.Select(b => b.Text));
    }

    [Fact]
    public void Game_with_status_is_shown_without_buttons()
    {
        var game = Game.FromEpic(new EpicGameData("Game", "ns", "id", null, null), Now);
        var giveaway = Giveaway.Detect(game.Id, Now, Now.AddDays(1), Now);

        var message = GiveawayMessageFormatter.Format(game, giveaway, Settings, UserGameStatus.Collection, withButtons: false);

        Assert.Null(message.Buttons);
        Assert.Contains(BotTexts.InCollectionLabel, message.Html);
        Assert.DoesNotContain("store.epicgames.com", message.Html);
    }

    [Fact]
    public void Buttons_after_choice_show_status_and_undo()
    {
        var gameId = Guid.CreateVersion7();

        var row = Assert.Single(Keyboards.ForGame(gameId, UserGameStatus.Ignored));

        Assert.Equal(BotTexts.IgnoredLabel, row[0].Text);
        Assert.Equal(CallbackData.Noop, row[0].CallbackData);
        Assert.Equal(CallbackData.Build(ButtonAction.ClearStatus, gameId), row[1].CallbackData);
    }
}

public class OwnerClaimCodeStoreTests
{
    [Fact]
    public void Without_code_claim_is_not_active()
    {
        var store = new OwnerClaimCodeStore();

        Assert.False(store.IsActive);
        Assert.Equal(ClaimResult.NotActive, store.TryConsume(1, "ANYTHING"));
    }

    [Fact]
    public void Correct_code_is_accepted_once_case_insensitively()
    {
        var store = new OwnerClaimCodeStore();
        var code = store.Generate();

        Assert.Equal(OwnerClaimCodeStore.CodeLength, code.Length);
        Assert.Equal(ClaimResult.Success, store.TryConsume(1, $"  {code.ToLowerInvariant()} "));
        Assert.False(store.IsActive);
        Assert.Equal(ClaimResult.NotActive, store.TryConsume(2, code));
    }

    [Fact]
    public void Account_is_locked_after_too_many_wrong_attempts()
    {
        var store = new OwnerClaimCodeStore();
        var code = store.Generate();

        for (var attempt = 0; attempt < OwnerClaimCodeStore.MaxFailedAttempts; attempt++)
        {
            Assert.Equal(ClaimResult.InvalidCode, store.TryConsume(1, "WRONG"));
        }

        Assert.Equal(ClaimResult.TooManyAttempts, store.TryConsume(1, code));
        Assert.Equal(ClaimResult.Success, store.TryConsume(2, code)); // другой аккаунт не заблокирован
    }
}
