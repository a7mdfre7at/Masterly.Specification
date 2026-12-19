using System.Linq.Expressions;
using Shouldly;

namespace Masterly.Specification.UnitTests;

/// <summary>
/// break-it p7 (query-sort-keys), F10: a conditional key whose test negates an ordering comparison of a reference
/// type that has comparison operators (System.Version here, or any class of the application that defines them)
/// cannot be given to OrderBy at all. The nullability of keys depends on a process-wide AppContext switch that other
/// tests flip, so these share the collection of the BI-3.8 coverage tests.
/// </summary>
[Collection(nameof(BreakItP5FixCoverageSortNullabilityCollection))]
public class BreakItP7SortKeyOperatorTests
{
    private sealed class Pack
    {
        public int Id { get; init; }

        public Version Release { get; init; } = new(1, 0);
    }

    private static readonly List<Pack> Packs =
    [
        new() { Id = 1, Release = new(2, 0) },
        new() { Id = 2, Release = new(1, 0) },
        new() { Id = 3, Release = new(3, 0) }
    ];

    private static readonly Version Two = new(2, 0);

    private static List<int> Evaluated<TKey>(Expression<Func<Pack, TKey>> key) =>
        [.. Spec.Query<Pack>().OrderBy(key).ThenBy(b => b.Id).Evaluate(Packs).Select(b => b.Id)];

    private static List<int> Linq<TKey>(Expression<Func<Pack, TKey>> key) =>
        [.. Packs.OrderBy(key.Compile()).ThenBy(b => b.Id).Select(b => b.Id)];

    [Fact]
    public void Negated_Ordering_Comparison_Of_A_Reference_Type_Should_Be_Accepted_By_OrderBy()
    {
        Linq(b => !(b.Release > Two) ? 1 : 2).ShouldBe([1, 2, 3]);
        Evaluated(b => !(b.Release > Two) ? 1 : 2).ShouldBe([1, 2, 3]);
    }

    [Fact]
    public void Ordering_Comparison_Equal_To_False_Of_A_Reference_Type_Should_Be_Accepted_By_OrderBy()
    {
        Linq(b => (b.Release > Two) == false ? 1 : 2).ShouldBe([1, 2, 3]);
        Evaluated(b => (b.Release > Two) == false ? 1 : 2).ShouldBe([1, 2, 3]);
    }
}
