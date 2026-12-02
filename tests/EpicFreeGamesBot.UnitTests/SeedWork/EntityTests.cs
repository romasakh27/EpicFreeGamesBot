using EpicFreeGamesBot.Domain.SeedWork;

namespace EpicFreeGamesBot.UnitTests.SeedWork;

public class EntityTests
{
    private sealed class Sample : Entity
    {
        public Sample() { }

        public Sample(Guid id) => Id = id;

        public void Raise(IDomainEvent domainEvent) => AddDomainEvent(domainEvent);
    }

    private sealed class Other : Entity
    {
        public Other(Guid id) => Id = id;
    }

    private sealed record SampleEvent : DomainEventBase;

    [Fact]
    public void New_entities_get_distinct_non_empty_ids()
    {
        var first = new Sample();
        var second = new Sample();

        Assert.NotEqual(Guid.Empty, first.Id);
        Assert.NotEqual(first.Id, second.Id);
    }

    [Fact]
    public void Entities_of_same_type_with_same_id_are_equal()
    {
        var id = Guid.CreateVersion7();

        var left = new Sample(id);
        var right = new Sample(id);

        Assert.Equal(left, right);
        Assert.True(left == right);
        Assert.Equal(left.GetHashCode(), right.GetHashCode());
    }

    [Fact]
    public void Entities_of_different_types_with_same_id_are_not_equal()
    {
        var id = Guid.CreateVersion7();

        Entity left = new Sample(id);
        Entity right = new Other(id);

        Assert.NotEqual(left, right);
        Assert.True(left != right);
    }

    [Fact]
    public void Comparison_with_null_is_safe()
    {
        Sample? missing = null;
        var entity = new Sample();

        Assert.False(entity == missing);
        Assert.True(missing == null);
        Assert.False(entity.Equals(null));
    }

    [Fact]
    public void Domain_events_are_collected_and_cleared()
    {
        var entity = new Sample();
        var domainEvent = new SampleEvent();

        entity.Raise(domainEvent);

        Assert.Same(domainEvent, Assert.Single(entity.DomainEvents));

        entity.ClearDomainEvents();

        Assert.Empty(entity.DomainEvents);
    }

    [Fact]
    public void Domain_event_occurred_on_is_utc_now()
    {
        var before = DateTime.UtcNow;

        var domainEvent = new SampleEvent();

        Assert.Equal(DateTimeKind.Utc, domainEvent.OccurredOn.Kind);
        Assert.InRange(domainEvent.OccurredOn, before, DateTime.UtcNow);
    }
}
