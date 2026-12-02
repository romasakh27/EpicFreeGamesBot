namespace EpicFreeGamesBot.Domain.SeedWork;

public abstract record DomainEventBase : IDomainEvent
{
    public DateTime OccurredOn { get; init; } = DateTime.UtcNow;
}
