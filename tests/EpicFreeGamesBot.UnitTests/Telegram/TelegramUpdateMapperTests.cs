using EpicFreeGamesBot.Application.Bot;
using EpicFreeGamesBot.Application.Bot.Commands;
using EpicFreeGamesBot.Infrastructure.Telegram;
using Telegram.Bot.Types;
using Telegram.Bot.Types.Enums;
using TgUser = Telegram.Bot.Types.User;

namespace EpicFreeGamesBot.UnitTests.Telegram;

public class TelegramUpdateMapperTests
{
    private static readonly TgUser From = new() { Id = 100, FirstName = "Roman", LastName = "S", Username = "roman" };

    [Theory]
    [InlineData("/start", "/start", null)]
    [InlineData("/claim ABC123", "/claim", "ABC123")]
    [InlineData("/claim@EpicBot  abc ", "/claim", "abc")]
    [InlineData("/FREE", "/free", null)]
    [InlineData("hello", "", null)]
    public void Commands_are_split(string text, string command, string? argument) =>
        Assert.Equal((command, argument), TelegramUpdateMapper.SplitCommand(text));

    [Fact]
    public void Private_messages_map_to_commands()
    {
        Assert.IsType<StartCommand>(TelegramUpdateMapper.Map(Text("/start")));
        Assert.IsType<HelpCommand>(TelegramUpdateMapper.Map(Text("/help")));
        Assert.IsType<ShowFreeGamesCommand>(TelegramUpdateMapper.Map(Text("/free")));
        Assert.IsType<ShowFreeGamesCommand>(TelegramUpdateMapper.Map(Text(BotTexts.FreeGamesButton)));
        Assert.IsType<UnknownMessageCommand>(TelegramUpdateMapper.Map(Text("привет")));

        var claim = Assert.IsType<ClaimOwnerCommand>(TelegramUpdateMapper.Map(Text("/claim XYZ")));
        Assert.Equal("XYZ", claim.Code);
        Assert.Equal(new TelegramUserInfo(100, "Roman S", "roman"), claim.From);
    }

    [Fact]
    public void Group_messages_are_ignored() =>
        Assert.Null(TelegramUpdateMapper.Map(Text("/start", ChatType.Group)));

    [Fact]
    public void Buttons_map_to_game_and_moderation_commands()
    {
        var gameId = Guid.CreateVersion7();
        var game = Assert.IsType<GameButtonCommand>(TelegramUpdateMapper.Map(Button(CallbackData.Build(ButtonAction.Ignore, gameId))));
        Assert.Equal((ButtonAction.Ignore, gameId, 7, "cb"), (game.Action, game.GameId, game.MessageId, game.CallbackQueryId));

        var userId = Guid.CreateVersion7();
        var moderation = Assert.IsType<ModerationButtonCommand>(TelegramUpdateMapper.Map(Button(CallbackData.Build(ButtonAction.Reject, userId))));
        Assert.False(moderation.Approve);
        Assert.Equal(userId, moderation.UserId);

        Assert.IsType<NoopButtonCommand>(TelegramUpdateMapper.Map(Button("garbage")));
    }

    [Fact]
    public void Blocking_the_bot_disables_notifications()
    {
        var update = new Update
        {
            MyChatMember = new ChatMemberUpdated
            {
                Chat = new Chat { Id = 100, Type = ChatType.Private },
                From = From,
                NewChatMember = new ChatMemberBanned { User = From },
                OldChatMember = new ChatMemberMember { User = From },
            },
        };

        Assert.Equal(new BotBlockedCommand(100), TelegramUpdateMapper.Map(update));
    }

    private static Update Text(string text, ChatType chatType = ChatType.Private) => new()
    {
        Message = new Message { Id = 1, Chat = new Chat { Id = 100, Type = chatType }, From = From, Text = text },
    };

    private static Update Button(string data) => new()
    {
        CallbackQuery = new CallbackQuery
        {
            Id = "cb",
            From = From,
            Data = data,
            Message = new Message { Id = 7, Chat = new Chat { Id = 100, Type = ChatType.Private } },
        },
    };
}
