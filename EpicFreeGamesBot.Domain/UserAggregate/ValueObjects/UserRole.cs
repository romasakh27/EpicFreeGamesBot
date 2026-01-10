using EpicFreeGamesBot.Domain.SeedWork;

namespace EpicFreeGamesBot.Domain.UserAggregate.ValueObjects;

public class UserRole(int id, string name) : Enumeration(id, name)
{
    public static readonly UserRole Admin = new UserRole(1, nameof(Admin));
    public static readonly UserRole User = new UserRole(2, nameof(User));
}