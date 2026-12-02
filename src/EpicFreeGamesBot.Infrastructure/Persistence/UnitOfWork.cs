using EpicFreeGamesBot.Application.DomainEvents;
using EpicFreeGamesBot.Domain.SeedWork;

namespace EpicFreeGamesBot.Infrastructure.Persistence;

/// <summary>
/// Сохранение и публикация доменных событий после успешного коммита (DESIGN.md §6.3).
/// События снимаются с сущностей до сохранения, поэтому вложенный вызов из обработчика не повторит их.
/// </summary>
internal sealed class UnitOfWork(AppDbContext dbContext, IDomainEventDispatcher dispatcher) : IUnitOfWork
{
    public async Task SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        var entities = dbContext.ChangeTracker.Entries<Entity>()
            .Select(entry => entry.Entity)
            .Where(entity => entity.DomainEvents.Count > 0)
            .ToList();

        var domainEvents = entities.SelectMany(entity => entity.DomainEvents).ToList();
        entities.ForEach(entity => entity.ClearDomainEvents());

        await dbContext.SaveChangesAsync(cancellationToken);

        if (domainEvents.Count > 0)
        {
            await dispatcher.DispatchAsync(domainEvents, cancellationToken);
        }
    }
}
