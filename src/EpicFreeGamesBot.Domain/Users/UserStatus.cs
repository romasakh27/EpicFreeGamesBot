using EpicFreeGamesBot.Domain.SeedWork;

namespace EpicFreeGamesBot.Domain.Users;

/// <summary>Статусы пользователя (DESIGN.md §3.2). В БД хранится <see cref="Enumeration.Id"/>.</summary>
public sealed class UserStatus : Enumeration
{
    public static readonly UserStatus Pending = new(1, nameof(Pending));
    public static readonly UserStatus Approved = new(2, nameof(Approved));
    public static readonly UserStatus Rejected = new(3, nameof(Rejected));
    public static readonly UserStatus Blocked = new(4, nameof(Blocked));

    private UserStatus(int id, string name) : base(id, name) { }
}
