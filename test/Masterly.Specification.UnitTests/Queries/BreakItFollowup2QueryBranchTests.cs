using Shouldly;

namespace Masterly.Specification.UnitTests;

/// <summary>
/// Follow-ups FQ15 and FQ16, in memory: a conditional branch that reads through a missing link its test does not
/// guard makes the key nullable and null there, as SQL gives NULL (FQ15), while a guarded one leaves the key as it is;
/// a test (a &gt; b) == false is unknown when a value is null, as EF Core sends it as NOT (a &gt; b) (FQ16). The
/// nullability of the keys depends on a process-wide AppContext switch that other tests flip, so these share the
/// collection of the BI-3.8 coverage tests.
/// </summary>
[Collection(nameof(BreakItP5FixCoverageSortNullabilityCollection))]
public class BreakItFollowup2QueryBranchTests
{
    private sealed class Author
    {
        public int Rank { get; init; }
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
        new() { Id = 3, Author = new() { Rank = 10 } },
        new() { Id = 4 }
    ];

    private static int[] Ids(QuerySpecification<Book> spec) => [.. spec.Evaluate(Books).Select(b => b.Id)];

    [Fact]
    public void An_Unguarded_Branch_Through_A_Missing_Link_Should_Make_The_Key_Null()
    {
        Spec.Query<Book>().OrderBy(b => b.Author!.Rank <= 0 ? -1 : b.Author!.Rank).Page(new KeysetPage(null, 1)).Describe().ShouldContain("AFTER");

        Ids(Spec.Query<Book>().OrderBy(b => b.Author!.Rank <= 0 ? -1 : b.Author!.Rank).ThenBy(b => b.Id)).ShouldBe([1, 4, 2, 3]);
        Ids(Spec.Query<Book>().OrderBy(b => b.Author!.Rank <= 0 ? -1 : b.Author!.Rank).Page(new KeysetPage(null, 10))).ShouldBe([2, 3]);
    }

    [Fact]
    public void A_Guarded_Branch_Should_Leave_The_Key_Not_Nullable()
    {
        Spec.Query<Book>().OrderBy(b => b.Author != null ? b.Author.Rank : 0).Page(new KeysetPage(null, 1)).Describe().ShouldNotContain("AFTER");
        Spec.Query<Book>().OrderBy(b => b.Author!.Rank > 5 ? b.Author.Rank : 0).Page(new KeysetPage(null, 1)).Describe().ShouldNotContain("AFTER");
    }

    [Fact]
    public void A_Comparison_Test_Equal_To_False_Should_Be_Unknown_Without_The_Link() =>
        Ids(Spec.Query<Book>().OrderBy(b => (b.Author!.Rank > 5) == false ? 1 : 2).ThenBy(b => b.Id)).ShouldBe([2, 1, 3, 4]);
}
