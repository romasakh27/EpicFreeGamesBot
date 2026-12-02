using EpicFreeGamesBot.Domain.Games;
using EpicFreeGamesBot.Domain.Giveaways;
using EpicFreeGamesBot.Domain.SeedWork;
using EpicFreeGamesBot.Domain.Settings;
using EpicFreeGamesBot.Domain.Users;
using EpicFreeGamesBot.Infrastructure.Persistence.Records;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace EpicFreeGamesBot.Infrastructure.Persistence.Configurations;

/// <summary>Enumeration хранится в БД своим Id (DESIGN.md §6.4).</summary>
internal sealed class EnumerationConverter<T>() : ValueConverter<T, int>(
    value => value.Id,
    id => Enumeration.FromId<T>(id))
    where T : Enumeration;

internal sealed class UserConfiguration : IEntityTypeConfiguration<User>
{
    public void Configure(EntityTypeBuilder<User> builder)
    {
        builder.ToTable("users");
        builder.HasKey(user => user.Id);
        builder.Property(user => user.Id).ValueGeneratedNever();

        builder.Property(user => user.TelegramId);
        builder.HasIndex(user => user.TelegramId).IsUnique();

        builder.Property(user => user.Name).HasMaxLength(User.MaxNameLength);
        builder.Property(user => user.Username).HasMaxLength(64);

        builder.Property(user => user.Role).HasConversion(new EnumerationConverter<UserRole>());
        builder.Property(user => user.Status).HasConversion(new EnumerationConverter<UserStatus>());

        // Owner ровно один (DESIGN.md §6.2): частичный уникальный индекс по role = Owner.
        builder.HasIndex(user => user.Role)
            .IsUnique()
            .HasFilter($"role = {UserRole.Owner.Id}")
            .HasDatabaseName("ix_users_single_owner");

        builder.Ignore(user => user.DomainEvents);
        builder.Ignore(user => user.IsApproved);
        builder.Ignore(user => user.IsAdmin);
        builder.Ignore(user => user.IsOwner);

        builder.HasMany(user => user.Games)
            .WithOne()
            .HasForeignKey("UserId")
            .OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(user => user.Games)
            .HasField("_games")
            .UsePropertyAccessMode(PropertyAccessMode.Field)
            .AutoInclude();
    }
}

internal sealed class UserGameConfiguration : IEntityTypeConfiguration<UserGame>
{
    public void Configure(EntityTypeBuilder<UserGame> builder)
    {
        builder.ToTable("user_games");
        builder.HasKey(userGame => userGame.Id);
        builder.Property(userGame => userGame.Id).ValueGeneratedNever();
        builder.Ignore(userGame => userGame.DomainEvents);

        builder.Property(userGame => userGame.Status).HasConversion<int>();
        builder.Property(userGame => userGame.Source).HasConversion<int>();

        builder.HasIndex("UserId", nameof(UserGame.GameId)).IsUnique();
        builder.HasOne<Game>()
            .WithMany()
            .HasForeignKey(userGame => userGame.GameId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class GameConfiguration : IEntityTypeConfiguration<Game>
{
    public void Configure(EntityTypeBuilder<Game> builder)
    {
        builder.ToTable("games");
        builder.HasKey(game => game.Id);
        builder.Property(game => game.Id).ValueGeneratedNever();
        builder.Ignore(game => game.DomainEvents);
        builder.Ignore(game => game.HasEpicId);

        builder.Property(game => game.Title).HasMaxLength(Game.MaxTitleLength);
        builder.Property(game => game.NormalizedTitle).HasMaxLength(Game.MaxTitleLength);
        builder.HasIndex(game => game.NormalizedTitle);

        builder.Property(game => game.EpicNamespace).HasMaxLength(128);
        builder.Property(game => game.EpicId).HasMaxLength(128);
        builder.HasIndex(game => new { game.EpicNamespace, game.EpicId }).IsUnique();

        builder.Property(game => game.PageSlug).HasMaxLength(256);
        builder.Property(game => game.ImageUrl).HasMaxLength(2048);
    }
}

internal sealed class GiveawayConfiguration : IEntityTypeConfiguration<Giveaway>
{
    public void Configure(EntityTypeBuilder<Giveaway> builder)
    {
        builder.ToTable("giveaways");
        builder.HasKey(giveaway => giveaway.Id);
        builder.Property(giveaway => giveaway.Id).ValueGeneratedNever();
        builder.Ignore(giveaway => giveaway.DomainEvents);
        builder.Ignore(giveaway => giveaway.IsNotified);

        builder.HasIndex(giveaway => new { giveaway.GameId, giveaway.StartsAt }).IsUnique();
        builder.HasIndex(giveaway => giveaway.EndsAt);
        builder.HasOne<Game>()
            .WithMany()
            .HasForeignKey(giveaway => giveaway.GameId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class BotSettingsConfiguration : IEntityTypeConfiguration<BotSettings>
{
    public void Configure(EntityTypeBuilder<BotSettings> builder)
    {
        builder.ToTable("bot_settings");
        builder.HasKey(settings => settings.Id);
        builder.Property(settings => settings.Id).ValueGeneratedNever();
        builder.Ignore(settings => settings.DomainEvents);

        builder.Property(settings => settings.EpicCountry).HasMaxLength(8);
        builder.Property(settings => settings.EpicLocale).HasMaxLength(16);
        builder.Property(settings => settings.TimeZoneId).HasMaxLength(64);
    }
}

internal sealed class GiveawayDeliveryConfiguration : IEntityTypeConfiguration<GiveawayDelivery>
{
    public void Configure(EntityTypeBuilder<GiveawayDelivery> builder)
    {
        builder.ToTable("giveaway_deliveries");
        builder.HasKey(delivery => delivery.Id);
        builder.HasIndex(delivery => new { delivery.GiveawayId, delivery.UserId }).IsUnique();
        builder.HasOne<Giveaway>().WithMany().HasForeignKey(delivery => delivery.GiveawayId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<User>().WithMany().HasForeignKey(delivery => delivery.UserId).OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class EpicCheckRunConfiguration : IEntityTypeConfiguration<EpicCheckRun>
{
    public void Configure(EntityTypeBuilder<EpicCheckRun> builder)
    {
        builder.ToTable("epic_check_runs");
        builder.HasKey(run => run.Id);
        builder.Property(run => run.Error).HasMaxLength(EpicCheckRun.MaxErrorLength);
        builder.HasIndex(run => run.StartedAt);
    }
}
