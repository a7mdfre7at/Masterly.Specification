using Shouldly;

namespace Masterly.Specification.UnitTests;

/// <summary>
/// Edge cases of the FQ9 and FQ11 fixes, on keys read without a link. The nullability of the keys depends on a
/// process-wide AppContext switch that other tests flip, so these share the collection of the BI-3.8 coverage tests.
/// </summary>
[Collection(nameof(BreakItP5FixCoverageSortNullabilityCollection))]
public class BreakItFollowup2QueryFollowupCoverageTests
{
    private sealed class Book
    {
        public int Id { get; init; }

        public int? Score { get; init; }

        public List<int> Awards { get; init; } = [];
    }

    private static readonly List<Book> Books =
    [
        new() { Id = 1, Score = 3, Awards = [5] },
        new() { Id = 2 },
        new() { Id = 3, Score = 1, Awards = [2, 9] }
    ];

    private static int[] Ids(QuerySpecification<Book> spec) => [.. spec.Evaluate(Books).Select(b => b.Id)];

    [Fact]
    public void A_Coalesce_Without_A_Link_Should_Be_Read_As_It_Is() =>
        Ids(Spec.Query<Book>().OrderBy(b => b.Score ?? 0)).ShouldBe([2, 3, 1]);

    // A Max whose value type cannot hold null makes even a key read through no link nullable, as MAX of no rows is
    // NULL in SQL; one that can hold null already gives null over no rows.
    [Fact]
    public void A_Max_Of_No_Rows_Should_Be_Null_With_Or_Without_A_Nullable_Result()
    {
        Spec.Query<Book>().OrderBy(b => b.Awards.Max()).Page(new KeysetPage(null, 1)).Describe().ShouldContain("AFTER");
        Ids(Spec.Query<Book>().OrderBy(b => b.Awards.Max()).Page(new KeysetPage(null, 10))).ShouldBe([1, 3]);
        Ids(Spec.Query<Book>().OrderByDescending(b => b.Awards.Max(x => (int?)x))).ShouldBe([3, 1, 2]);
    }
}
