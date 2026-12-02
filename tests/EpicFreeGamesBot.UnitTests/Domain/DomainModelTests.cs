using EpicFreeGamesBot.Domain.Games;
using EpicFreeGamesBot.Domain.Giveaways;
using EpicFreeGamesBot.Domain.SeedWork;
using EpicFreeGamesBot.Domain.Users;

namespace EpicFreeGamesBot.UnitTests.Domain;

public class UserTests
{
    private static readonly DateTime Now = new(2026, 12, 2, 10, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void Register_creates_pending_user_and_raises_event()
    {
        var user = User.Register(42, "  Roman ", "@roman", Now);

        Assert.Equal(UserStatus.Pending, user.Status);
        Assert.Equal(UserRole.User, user.Role);
        Assert.Equal("Roman", user.Name);
        Assert.Equal("roman", user.Username);
        Assert.True(user.NotificationsEnabled);
        Assert.IsType<UserRegistered>(Assert.Single(user.DomainEvents));
    }

    [Fact]
    public void Register_requires_positive_telegram_id_and_substitutes_empty_name()
    {
        Assert.Throws<DomainException>(() => User.Register(0, "x", null, Now));
        Assert.Equal("id7", User.Register(7, "   ", null, Now).Name);
    }

    [Fact]
    public void Request_can_be_processed_only_once()
    {
        var user = User.Register(1, "A", null, Now);
        user.ClearDomainEvents();

        Assert.True(user.Approve(Now));
        Assert.False(user.Approve(Now));
        Assert.False(user.Reject(Now));
        Assert.Equal(UserStatus.Approved, user.Status);
        Assert.IsType<UserApproved>(Assert.Single(user.DomainEvents));
    }

    [Fact]
    public void Reject_raises_event()
    {
        var user = User.Register(1, "A", null, Now);
        user.ClearDomainEvents();

        Assert.True(user.Reject(Now));
        Assert.Equal(UserStatus.Rejected, user.Status);
        Assert.IsType<UserRejected>(Assert.Single(user.DomainEvents));
    }

    [Fact]
    public void Become_owner_approves_without_approval_event()
    {
        var user = User.Register(1, "A", null, Now);
        user.ClearDomainEvents();

        user.BecomeOwner(Now);

        Assert.True(user.IsOwner);
        Assert.True(user.IsAdmin);
        Assert.Empty(user.DomainEvents);
    }

    [Fact]
    public void Only_approved_users_manage_games()
    {
        var pending = User.Register(1, "A", null, Now);
        Assert.Throws<DomainException>(() => pending.SetGameStatus(Guid.NewGuid(), UserGameStatus.Collection, GameSource.Giveaway, Now));
    }

    [Fact]
    public void Game_status_can_be_set_moved_and_cleared()
    {
        var user = Approved();
        var gameId = Guid.NewGuid();

        user.SetGameStatus(gameId, UserGameStatus.Collection, GameSource.Giveaway, Now);
        user.SetGameStatus(gameId, UserGameStatus.Ignored, GameSource.Giveaway, Now);

        Assert.Equal(UserGameStatus.Ignored, user.GetGameStatus(gameId));
        Assert.Single(user.Games);

        Assert.True(user.ClearGameStatus(gameId));
        Assert.False(user.ClearGameStatus(gameId));
        Assert.Null(user.GetGameStatus(gameId));
    }

    private static User Approved()
    {
        var user = User.Register(1, "A", null, Now);
        user.Approve(Now);
        return user;
    }
}

public class GameAndGiveawayTests
{
    private static readonly DateTime Now = new(2026, 12, 2, 10, 0, 0, DateTimeKind.Utc);

    [Theory]
    [InlineData("The Witcher® 3: Wild Hunt™", "the witcher 3 wild hunt")]
    [InlineData("  Bread   and Fred  ", "bread and fred")]
    [InlineData("LISA: Definitive Edition", "lisa definitive edition")]
    [InlineData("Firestone - кликер idle", "firestone кликер idle")]
    public void Titles_are_normalized(string title, string expected) =>
        Assert.Equal(expected, TitleNormalizer.Normalize(title));

    [Fact]
    public void Epic_data_updates_game_but_keeps_known_slug_and_image()
    {
        var game = Game.FromEpic(new EpicGameData("Game", "ns", "id", "slug", "https://img"), Now);

        game.ApplyEpicData(new EpicGameData("Game: Remastered", "ns", "id", null, null));

        Assert.Equal("game remastered", game.NormalizedTitle);
        Assert.Equal("slug", game.PageSlug);
        Assert.Equal("https://img", game.ImageUrl);
        Assert.Throws<DomainException>(() => game.ApplyEpicData(new EpicGameData("  ", "ns", "id", null, null)));
    }

    [Fact]
    public void Giveaway_interval_is_validated_and_checked()
    {
        Assert.Throws<DomainException>(() => Giveaway.Detect(Guid.NewGuid(), Now, Now, Now));

        var giveaway = Giveaway.Detect(Guid.NewGuid(), Now, Now.AddDays(7), Now);

        Assert.True(giveaway.IsActiveAt(Now));
        Assert.False(giveaway.IsActiveAt(Now.AddDays(7)));
    }

    [Fact]
    public void Notified_time_is_set_once()
    {
        var giveaway = Giveaway.Detect(Guid.NewGuid(), Now, Now.AddDays(7), Now);

        giveaway.MarkNotified(Now);
        giveaway.MarkNotified(Now.AddHours(1));

        Assert.Equal(Now, giveaway.NotifiedAt);
    }
}
