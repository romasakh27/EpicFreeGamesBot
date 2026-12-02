using EpicFreeGamesBot.Domain.SeedWork;

namespace EpicFreeGamesBot.UnitTests.SeedWork;

public class EnumerationTests
{
    private sealed class Color : Enumeration
    {
        public static readonly Color Red = new(1, nameof(Red));
        public static readonly Color Green = new(2, nameof(Green));

        // Не значение перечисления: не должно попадать в GetAll.
        public static readonly string Description = "colors";

        private Color(int id, string name) : base(id, name) { }
    }

    private sealed class Size : Enumeration
    {
        public static readonly Size Small = new(1, nameof(Small));

        private Size(int id, string name) : base(id, name) { }
    }

    [Fact]
    public void GetAll_returns_only_declared_values()
    {
        var all = Enumeration.GetAll<Color>().ToList();

        Assert.Equal([Color.Red, Color.Green], all);
    }

    [Fact]
    public void FromId_and_FromName_find_values()
    {
        Assert.Same(Color.Green, Enumeration.FromId<Color>(2));
        Assert.Same(Color.Red, Enumeration.FromName<Color>("Red"));
    }

    [Fact]
    public void FromId_and_FromName_throw_for_unknown_values()
    {
        Assert.Throws<InvalidOperationException>(() => Enumeration.FromId<Color>(42));
        Assert.Throws<InvalidOperationException>(() => Enumeration.FromName<Color>("Blue"));
    }

    [Fact]
    public void Values_of_different_types_with_same_id_are_not_equal()
    {
        Enumeration color = Color.Red;
        Enumeration size = Size.Small;

        Assert.Equal(color.Id, size.Id);
        Assert.NotEqual(color, size);
        Assert.True(color != size);
    }

    [Fact]
    public void Values_are_ordered_by_id()
    {
        Assert.True(Color.Red.CompareTo(Color.Green) < 0);
        Assert.True(Color.Red.CompareTo(null) > 0);
    }

    [Fact]
    public void ToString_returns_name() => Assert.Equal("Green", Color.Green.ToString());
}
