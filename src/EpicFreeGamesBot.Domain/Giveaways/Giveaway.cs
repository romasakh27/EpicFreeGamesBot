using EpicFreeGamesBot.Domain.SeedWork;

namespace EpicFreeGamesBot.Domain.Giveaways;

/// <summary>
/// Раздача: игра бесплатна в интервале [<see cref="StartsAt"/>, <see cref="EndsAt"/>) (UTC).
/// Уникальна по (GameId, StartsAt). <see cref="NotifiedAt"/> заполнено — рассылка по ней выполнена (DESIGN.md §5.4).
/// </summary>
public sealed class Giveaway : Entity, IAggregateRoot
{
    private Giveaway() { }

    public Guid GameId { get; private set; }

    public DateTime StartsAt { get; private set; }

    public DateTime EndsAt { get; private set; }

    public DateTime DetectedAt { get; private set; }

    public DateTime? NotifiedAt { get; private set; }

    public bool IsNotified => NotifiedAt is not null;

    public static Giveaway Detect(Guid gameId, DateTime startsAt, DateTime endsAt, DateTime now)
    {
        if (endsAt <= startsAt)
        {
            throw new DomainException("Giveaway must end after it starts.");
        }

        return new Giveaway
        {
            GameId = gameId,
            StartsAt = startsAt,
            EndsAt = endsAt,
            DetectedAt = now,
        };
    }

    public bool IsActiveAt(DateTime moment) => StartsAt <= moment && moment < EndsAt;

    /// <summary>Отметить, что рассылка выполнена (или не нужна — первый запуск).</summary>
    public void MarkNotified(DateTime now) => NotifiedAt ??= now;

    /// <summary>Epic иногда сдвигает конец акции — храним актуальное значение.</summary>
    public void UpdateEnd(DateTime endsAt)
    {
        if (endsAt > StartsAt)
        {
            EndsAt = endsAt;
        }
    }
}
