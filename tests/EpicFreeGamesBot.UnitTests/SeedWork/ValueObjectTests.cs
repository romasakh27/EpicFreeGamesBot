using EpicFreeGamesBot.Domain.SeedWork;

namespace EpicFreeGamesBot.UnitTests.SeedWork;

public class ValueObjectTests
{
    private sealed class Money(decimal amount, string? currency) : ValueObject
    {
        protected override IEnumerable<object?> GetEqualityComponents()
        {
            yield return amount;
            yield return currency;
        }
    }

    private sealed class OtherMoney(decimal amount, string? currency) : ValueObject
    {
        protected override IEnumerable<object?> GetEqualityComponents()
        {
            yield return amount;
            yield return currency;
        }
    }

    [Fact]
    public void Value_objects_with_same_components_are_equal()
    {
        var left = new Money(10m, "UZS");
        var right = new Money(10m, "UZS");

        Assert.Equal(left, right);
        Assert.True(left == right);
        Assert.Equal(left.GetHashCode(), right.GetHashCode());
    }

    [Fact]
    public void Value_objects_with_different_components_are_not_equal()
    {
        Assert.NotEqual(new Money(10m, "UZS"), new Money(11m, "UZS"));
        Assert.NotEqual(new Money(10m, "UZS"), new Money(10m, "USD"));
    }

    [Fact]
    public void Null_components_are_supported()
    {
        Assert.Equal(new Money(1m, null), new Money(1m, null));
        Assert.NotEqual(new Money(1m, null), new Money(1m, "UZS"));
    }

    [Fact]
    public void Value_objects_of_different_types_are_not_equal()
    {
        ValueObject left = new Money(10m, "UZS");
        ValueObject right = new OtherMoney(10m, "UZS");

        Assert.NotEqual(left, right);
    }
}
