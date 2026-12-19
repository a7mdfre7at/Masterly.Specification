using Shouldly;

namespace Masterly.Specification.UnitTests;

public class SortOperationCoverageTests
{
    private enum Level
    {
        Low,
        Medium,
        High
    }

    // Comparable, but without ordering operators.
    private readonly record struct Rank(int Value) : IComparable<Rank>
    {
        public int CompareTo(Rank other) => Value.CompareTo(other.Value);
    }

    // Neither comparable nor ordered.
    private sealed record Label(string Text);

    private sealed record Item(int Id, string? Name, Level Level, Level? OptionalLevel, Rank Key, Label Label);

    private static readonly Rank First = new(1);
    private static readonly Rank Second = new(2);
    private static readonly Rank Third = new(3);

    private static readonly List<Item> Items =
    [
        new(1, "Bravo", Level.Medium, Level.High, Second, new("b")),
        new(2, null, Level.Low, null, Third, new("c")),
        new(3, "Alpha", Level.High, Level.Low, First, new("a")),
        new(4, "Charlie", Level.Low, Level.Medium, Second, new("d"))
    ];

    [Fact]
    public void SeekAfter_Null_On_A_Reference_Key_Should_Keep_Every_Item_After_Null()
    {
        var query = Spec.Query<Item>().OrderBy(i => i.Name).SeekAfter<string?>(null);

        query.Evaluate(Items).Select(i => i.Id).ShouldBe([3, 1, 4]);
        Items.AsQueryable().Where(query.SeekPredicate!).Select(i => i.Id).OrderBy(id => id).ShouldBe([1, 3, 4]);
    }

    [Fact]
    public void SeekAfter_Null_On_A_Nullable_Value_Key_Should_Keep_Every_Item_After_Null()
    {
        var query = Spec.Query<Item>().OrderBy(i => i.OptionalLevel).SeekAfter<Level?>(null);

        query.Evaluate(Items).Select(i => i.Id).ShouldBe([3, 4, 1]);
    }

    [Fact]
    public void SeekAfter_On_An_Enum_Key_Should_Compare_The_Underlying_Values()
    {
        Spec.Query<Item>().OrderBy(i => i.Level).SeekAfter(Level.Low)
            .Evaluate(Items).Select(i => i.Id).ShouldBe([1, 3]);

        Spec.Query<Item>().OrderByDescending(i => i.Level).SeekAfter(Level.High)
            .Evaluate(Items).Select(i => i.Id).ShouldBe([1, 2, 4]);
    }

    [Fact]
    public void SeekAfter_On_A_Nullable_Enum_Key_Should_Compare_The_Underlying_Values()
    {
        var query = Spec.Query<Item>().OrderBy(i => i.OptionalLevel).SeekAfter<Level?>(Level.Low);

        query.Evaluate(Items).Select(i => i.Id).ShouldBe([4, 1]);
        Items.AsQueryable().Where(query.SeekPredicate!).Select(i => i.Id).ShouldBe([1, 4]);
    }

    [Fact]
    public void SeekAfter_Should_Accept_A_Boxed_Key_Of_The_Sort_Key_Type()
    {
        // KeysetPage carries the key as an object.
        Spec.Query<Item>().OrderBy(i => i.OptionalLevel).Page(new KeysetPage(Level.Medium, 10))
            .Evaluate(Items).Select(i => i.Id).ShouldBe([1]);
    }

    [Fact]
    public void SeekAfter_On_A_Key_Without_Ordering_Operators_Should_Use_CompareTo()
    {
        var ascending = Spec.Query<Item>().OrderBy(i => i.Key).SeekAfter(First);
        var descending = Spec.Query<Item>().OrderByDescending(i => i.Key).SeekAfter(Third);

        ascending.Evaluate(Items).Select(i => i.Id).ShouldBe([1, 4, 2]);
        descending.Evaluate(Items).Select(i => i.Id).ShouldBe([1, 4, 3]);
        Items.AsQueryable().Where(ascending.SeekPredicate!).Count().ShouldBe(3);
    }

    [Fact]
    public void SeekAfter_On_A_Key_That_Cannot_Be_Ordered_Should_Be_Refused()
    {
        Should.Throw<InvalidOperationException>(() => Spec.Query<Item>().OrderBy(i => i.Label).SeekAfter(new Label("b")))
            .Message.ShouldContain("GreaterThan");
    }
}
