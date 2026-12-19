using Shouldly;

namespace Masterly.Specification.UnitTests;

/// <summary>
/// Follow-up FQ17, in memory: the right side of ?? that reads through a missing link its context does not prove
/// present makes the key nullable and null there, as SQL gives NULL, while a right side that reads no link, or only a
/// guarded one, leaves the key as it is. The nullability of the keys depends on a process-wide AppContext switch that
/// other tests flip, so these share the collection of the BI-3.8 coverage tests.
/// </summary>
[Collection(nameof(BreakItP5FixCoverageSortNullabilityCollection))]
public class BreakItFollowup2QueryCoalesceTests
{
    private sealed class Author
    {
        public int? Bonus { get; init; }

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
        new() { Id = 3, Author = new() { Rank = 10, Bonus = 1 } },
        new() { Id = 4 }
    ];

    private static int[] Ids(QuerySpecification<Book> spec) => [.. spec.Evaluate(Books).Select(b => b.Id)];

    [Fact]
    public void The_Right_Side_Of_Coalesce_Through_A_Missing_Link_Should_Make_The_Key_Null()
    {
        Spec.Query<Book>().OrderBy(b => b.Author!.Bonus ?? b.Author!.Rank).Page(new KeysetPage(null, 1)).Describe().ShouldContain("AFTER");

        Ids(Spec.Query<Book>().OrderBy(b => b.Author!.Bonus ?? b.Author!.Rank).ThenBy(b => b.Id)).ShouldBe([1, 4, 3, 2]);
        Ids(Spec.Query<Book>().OrderBy(b => b.Author!.Bonus ?? b.Author!.Rank).Page(new KeysetPage(null, 10))).ShouldBe([3, 2]);
    }

    [Fact]
    public void A_Nullable_Value_Through_A_Missing_Link_Should_Fall_Back_In_Coalesce() =>
        Ids(Spec.Query<Book>().OrderBy(b => (b.Author!.Bonus ?? (int?)b.Author!.Rank) ?? 7).ThenBy(b => b.Id)).ShouldBe([3, 2, 1, 4]);

    [Fact]
    public void A_Right_Side_That_Reads_No_Link_Or_A_Guarded_One_Should_Leave_The_Key_Not_Nullable()
    {
        Spec.Query<Book>().OrderBy(b => b.Author!.Bonus ?? b.Id).Page(new KeysetPage(null, 1)).Describe().ShouldNotContain("AFTER");
        Spec.Query<Book>().OrderBy(b => b.Author != null ? b.Author.Bonus ?? b.Author.Rank : 0).Page(new KeysetPage(null, 1))
            .Describe().ShouldNotContain("AFTER");
    }
}
