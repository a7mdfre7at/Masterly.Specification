using System.Linq.Expressions;
using Shouldly;

namespace Masterly.Specification.UnitTests;

/// <summary>
/// break-it p7 (query-sort-keys), F1: a key that reads Nullable&lt;T&gt;.HasValue, with no navigation at all, must be
/// evaluated in memory as C# (and SQL's IS NOT NULL) gives it. The nullability of keys depends on a process-wide
/// AppContext switch that other tests flip, so these share the collection of the BI-3.8 coverage tests.
/// </summary>
[Collection(nameof(BreakItP5FixCoverageSortNullabilityCollection))]
public class BreakItP7SortKeyHasValueTests
{
    private sealed class Book
    {
        public int Id { get; init; }

        public int? Bonus { get; init; }
    }

    private static readonly List<Book> Books =
    [
        new() { Id = 1 },
        new() { Id = 2, Bonus = 3 },
        new() { Id = 3 },
        new() { Id = 4, Bonus = 0 },
        new() { Id = 5, Bonus = -1 }
    ];

    private static List<int> Evaluated<TKey>(Expression<Func<Book, TKey>> key) =>
        [.. Spec.Query<Book>().OrderBy(key).ThenBy(b => b.Id).Evaluate(Books).Select(b => b.Id)];

    private static List<int> Linq<TKey>(Expression<Func<Book, TKey>> key) =>
        [.. Books.OrderBy(key.Compile()).ThenBy(b => b.Id).Select(b => b.Id)];

    // "Nulls last": rows with a bonus first. LINQ to Objects and SQL give 2,4,5,1,3.
    [Fact]
    public void Not_HasValue_Key_Should_Put_The_Rows_Without_A_Value_Last()
    {
        Linq(b => !b.Bonus.HasValue).ShouldBe([2, 4, 5, 1, 3]);
        Evaluated(b => !b.Bonus.HasValue).ShouldBe([2, 4, 5, 1, 3]);
    }

    [Fact]
    public void Not_HasValue_Conditional_Key_Should_Not_Throw()
    {
        Linq(b => !b.Bonus.HasValue ? -1 : b.Bonus.Value).ShouldBe([1, 3, 5, 4, 2]);
        Evaluated(b => !b.Bonus.HasValue ? -1 : b.Bonus.Value).ShouldBe([1, 3, 5, 4, 2]);
    }

    [Fact]
    public void Not_HasValue_Conditional_Rank_Should_Order_As_Linq()
    {
        Linq(b => !b.Bonus.HasValue ? 1 : 0).ShouldBe([2, 4, 5, 1, 3]);
        Evaluated(b => !b.Bonus.HasValue ? 1 : 0).ShouldBe([2, 4, 5, 1, 3]);
    }

    // Paging "nulls last" by keyset in memory: after the rows whose key is false come the rows whose key is true.
    [Fact]
    public void Not_HasValue_Key_Should_Reach_The_Rows_Without_A_Value_When_Seeking()
    {
        List<int> page = [.. Spec.Query<Book>().OrderBy(b => !b.Bonus.HasValue).Take(10).SeekAfter(false).Evaluate(Books).Select(b => b.Id).Order()];

        page.ShouldBe([1, 3]);
    }
}
