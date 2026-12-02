namespace EpicFreeGamesBot.Domain.SeedWork;

/// <summary>
/// Фиксирует изменения агрегатов одной транзакцией и после успешного сохранения
/// публикует накопленные доменные события (DESIGN.md §6.3).
/// </summary>
public interface IUnitOfWork
{
    Task SaveChangesAsync(CancellationToken cancellationToken = default);
}
