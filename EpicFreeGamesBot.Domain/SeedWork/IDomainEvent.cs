namespace EpicFreeGamesBot.Domain.SeedWork;

public interface IDomainEvent
{
    DateTime OccuredOn { get; }
}