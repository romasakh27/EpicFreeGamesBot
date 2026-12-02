namespace EpicFreeGamesBot.Domain.SeedWork;

/// <summary>
/// Доменное событие. Публикуется внутри процесса после успешного сохранения (DESIGN.md §6.3).
/// </summary>
public interface IDomainEvent
{
    /// <summary>Момент возникновения, UTC.</summary>
    DateTime OccurredOn { get; }
}
