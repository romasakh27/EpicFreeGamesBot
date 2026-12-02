using EpicFreeGamesBot.Domain.SeedWork;

namespace EpicFreeGamesBot.Domain.Users;

/// <summary>Фиксированные роли (DESIGN.md §3.1). В БД хранится <see cref="Enumeration.Id"/>.</summary>
public sealed class UserRole : Enumeration
{
    public static readonly UserRole User = new(1, nameof(User));
    public static readonly UserRole Admin = new(2, nameof(Admin));
    public static readonly UserRole Owner = new(3, nameof(Owner));

    private UserRole(int id, string name) : base(id, name) { }
}
