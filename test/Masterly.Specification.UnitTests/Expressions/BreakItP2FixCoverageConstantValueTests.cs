using System.Collections.Immutable;
using System.Linq.Expressions;
using Shouldly;

namespace Masterly.Specification.UnitTests;

public class BreakItP2FixCoverageConstantValueTests
{
    private sealed class Item
    {
        public object? Tag { get; init; }
    }

    private sealed record Owner(string Name);

    private static readonly SpecificationEqualityComparer<Item> Comparer = SpecificationEqualityComparer<Item>.Instance;

    private static ISpecification<Item> Matching(object? value)
    {
        ParameterExpression x = Expression.Parameter(typeof(Item), "x");
        Expression body = Expression.Call(
            typeof(object).GetMethod(nameof(object.Equals), [typeof(object), typeof(object)])!,
            Expression.Constant(value, typeof(object)),
            Expression.Property(x, nameof(Item.Tag)));

        return Spec.Where(Expression.Lambda<Func<Item, bool>>(body, x));
    }

    private static void ShouldBeEqual(object? left, object? right)
    {
        Comparer.Equals(Matching(left), Matching(right)).ShouldBeTrue();
        Comparer.Equals(Matching(right), Matching(left)).ShouldBeTrue();
        Comparer.GetHashCode(Matching(left)).ShouldBe(Comparer.GetHashCode(Matching(right)));
    }

    private static void ShouldDiffer(object? left, object? right)
    {
        Comparer.Equals(Matching(left), Matching(right)).ShouldBeFalse();
        Comparer.Equals(Matching(right), Matching(left)).ShouldBeFalse();
    }

    [Fact]
    public void Scalars_Should_Be_Equal_Only_With_The_Same_Representation()
    {
        DateTime instant = new(2024, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        ShouldBeEqual(instant, new DateTime(2024, 1, 1, 0, 0, 0, DateTimeKind.Utc));
        ShouldDiffer(instant, DateTime.SpecifyKind(instant, DateTimeKind.Unspecified));
        ShouldDiffer(instant, instant.AddTicks(1));

        DateTimeOffset offset = new(2024, 1, 1, 0, 0, 0, TimeSpan.Zero);
        ShouldBeEqual(offset, new DateTimeOffset(2024, 1, 1, 0, 0, 0, TimeSpan.Zero));
        ShouldDiffer(offset, offset.ToOffset(TimeSpan.FromHours(2)));

        ShouldBeEqual(1.5, 1.5);
        ShouldDiffer(0.0, -0.0);
        ShouldBeEqual(1.5f, 1.5f);
        ShouldDiffer(0f, -0f);
        ShouldBeEqual(1.0m, 1.0m);
        ShouldDiffer(1m, 1.0m);
        ShouldDiffer(1m, 2m);
    }

    [Fact]
    public void Other_Values_Should_Be_Compared_With_Equals()
    {
        ShouldBeEqual(null, null);
        ShouldBeEqual(3, 3);
        ShouldDiffer(3, 4);
        ShouldBeEqual(new Owner("a"), new Owner("a"));
        ShouldDiffer(new Owner("a"), new Owner("b"));
    }

    [Fact]
    public void Plain_Sequences_Should_Be_Compared_By_Content()
    {
        ShouldBeEqual("AB", new[] { 'A', 'B' });
        ShouldBeEqual(new List<string?> { "a", null }, new[] { "a", null });
        ShouldBeEqual(ImmutableArray.Create(1, 2), new List<int> { 1, 2 });
        ShouldDiffer(new[] { 1, 2 }, new[] { 1, 3 });
        ShouldDiffer(new[] { 0.0 }, new[] { -0.0 });
    }

    [Fact]
    public void Other_Collections_Should_Be_Equal_Only_To_Themselves()
    {
        HashSet<string> set = ["a"];
        ShouldBeEqual(set, set);
        ShouldDiffer(set, new HashSet<string> { "a" });
        ShouldDiffer(new List<object> { 1 }, new List<object> { 1 });
        ShouldDiffer("a", new HashSet<char> { 'a' });
    }

    [Fact]
    public void Value_Type_Collections_That_Are_Not_Plain_Should_Be_Compared_With_Equals()
    {
        char[] letters = ['a', 'b'];
        ShouldBeEqual(new ArraySegment<char>(letters), new ArraySegment<char>(letters));
        ShouldDiffer(new ArraySegment<char>(letters), new HashSet<char> { 'a', 'b' });

        ShouldBeEqual(default(ImmutableArray<int>), default(ImmutableArray<int>));
        ShouldDiffer(default(ImmutableArray<int>), ImmutableArray<int>.Empty);
    }
}
