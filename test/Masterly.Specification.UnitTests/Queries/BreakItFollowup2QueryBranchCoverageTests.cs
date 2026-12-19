using System.Linq.Expressions;
using Shouldly;

namespace Masterly.Specification.UnitTests;

/// <summary>
/// The tests that prove a conditional branch guarded (FQ15): a negated ordering comparison and an equality with a
/// value that cannot be null each prove the link present on the branch they lead to, so the key stays not nullable and
/// evaluates without the link. A negated bool value does not: it is unknown without the link (BI-7.10). The
/// nullability of the keys depends on a process-wide AppContext switch that other tests flip, so these share the
/// collection of the BI-3.8 coverage tests.
/// </summary>
[Collection(nameof(BreakItP5FixCoverageSortNullabilityCollection))]
public class BreakItFollowup2QueryBranchCoverageTests
{
    private sealed class Author
    {
        public int Rank { get; init; }

        public bool Active { get; init; }
    }

    private sealed class Book
    {
        public int Id { get; init; }

        public Author? Author { get; init; }
    }

    private static readonly List<Book> Books =
    [
        new() { Id = 1 },
        new() { Id = 2, Author = new() { Rank = 3 } },
        new() { Id = 3, Author = new() { Rank = 10, Active = true } }
    ];

    [Fact]
    public void A_Branch_Its_Test_Proves_Present_Should_Leave_The_Key_Not_Nullable()
    {
        List<Expression<Func<Book, int>>> keys =
        [
            b => !(b.Author!.Rank > 5) ? b.Author.Rank : 0,
            b => (b.Author!.Rank > 5) == false ? b.Author.Rank : 0,
            b => b.Author!.Rank == 10 ? b.Author.Rank : 0,
            b => b.Author!.Rank != 10 ? 0 : b.Author.Rank
        ];

        foreach (Expression<Func<Book, int>> key in keys)
        {
            Spec.Query<Book>().OrderBy(key).Page(new KeysetPage(null, 1)).Describe().Contains("AFTER").ShouldBeFalse(key.ToString());
            Spec.Query<Book>().OrderBy(key).Evaluate(Books).Count().ShouldBe(3, key.ToString());
        }
    }
}
