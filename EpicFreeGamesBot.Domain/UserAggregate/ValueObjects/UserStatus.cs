using EpicFreeGamesBot.Domain.SeedWork;

namespace EpicFreeGamesBot.Domain.UserAggregate.ValueObjects;

public class UserStatus(int id, string name) : Enumeration(id, name)
{
    public static readonly UserStatus Pending = new UserStatus(1, nameof(Pending));
    public static readonly UserStatus Approved = new UserStatus(2, nameof(Approved));
    public static readonly UserStatus Rejected = new UserStatus(3, nameof(Rejected));
    public static readonly UserStatus Deleted = new UserStatus(4, nameof(Deleted));
}
