using Shouldly;

namespace Masterly.Specification.UnitTests;

/// <summary>
/// Break-it follow-up FQ4 of BI-6.21: a value-type sort key read through an optional navigation, evaluated in
/// memory (a), and a computed key read through one (b). The nullability of the keys depends on a process-wide
/// AppContext switch that other tests flip, so these share the collection of the BI-3.8 coverage tests.
/// </summary>
[Collection(nameof(BreakItP5FixCoverageSortNullabilityCollection))]
public class BreakItFollowupQuerySortTests
{
    private sealed class Author
    {
        public int Rank { get; init; }

        public int? Bonus { get; init; }

        public string Name { get; init; } = "";

        public DateTime Born { get; init; }
    }

    private sealed class Book
    {
        public int Id { get; init; }

        public Author? Author { get; init; }

        public List<Book> Related { get; init; } = [];
    }

    private static readonly Author Ann = new() { Rank = 10, Name = "Ann", Born = new DateTime(1990, 1, 1) };
    private static readonly Author Bob = new() { Rank = 20, Bonus = 5, Name = "Bob", Born = new DateTime(2000, 1, 1) };

    private static readonly List<Book> Books =
    [
        new() { Id = 1 },
        new() { Id = 2, Author = Bob },
        new() { Id = 3, Author = Ann },
        new() { Id = 4 }
    ];

    // As in SQL, the key of a book without an author is null: first ascending, last descending.
    [Fact]
    public void Evaluate_Should_Order_A_Value_Key_Through_A_Missing_Optional_Navigation_As_Null()
    {
        Spec.Query<Book>().OrderBy(b => b.Author!.Rank).Evaluate(Books).Select(b => b.Id).ShouldBe([1, 4, 3, 2]);
        Spec.Query<Book>().OrderByDescending(b => b.Author!.Rank).Evaluate(Books).Select(b => b.Id).ShouldBe([2, 3, 1, 4]);
    }

    [Fact]
    public void Evaluate_Should_Order_A_Computed_Value_Key_Through_A_Missing_Optional_Navigation_As_Null()
    {
        Spec.Query<Book>().OrderBy(b => b.Author!.Rank + 1).Evaluate(Books).Select(b => b.Id).ShouldBe([1, 4, 3, 2]);
        Spec.Query<Book>().OrderByDescending(b => b.Author!.Rank + 1).Evaluate(Books).Select(b => b.Id).ShouldBe([2, 3, 1, 4]);
    }

    [Fact]
    public void A_Computed_Value_Key_Read_Through_An_Optional_Navigation_Should_Count_As_Nullable()
    {
        Spec.Query<Book>().OrderBy(b => b.Author!.Rank + 1).Page(new KeysetPage(null, 1)).Describe().ShouldContain("AFTER");
    }

    public static TheoryData<bool, bool> Directions => new() { { false, false }, { true, false }, { false, true }, { true, true } };

    // Keyset pages of one row each, in memory, the way the queryable tests of BI-6.21 page the database.
    [Theory]
    [MemberData(nameof(Directions))]
    public void Keyset_Paging_In_Memory_Should_Reach_Every_Row_When_A_Value_Key_Goes_Through_An_Optional_Navigation(bool descending, bool computed)
    {
        List<int> seen = [];
        object? after = null;

        for (int page = 0; page < 10; page++)
        {
            QuerySpecification<Book> spec = (descending, computed) switch
            {
                (false, false) => Spec.Query<Book>().OrderBy(b => b.Author!.Rank),
                (true, false) => Spec.Query<Book>().OrderByDescending(b => b.Author!.Rank),
                (false, true) => Spec.Query<Book>().OrderBy(b => b.Author!.Rank + 1),
                (true, true) => Spec.Query<Book>().OrderByDescending(b => b.Author!.Rank + 1)
            };

            if (page == 0)
                spec.Take(1);
            else
                spec.Page(new KeysetPage(after, 1));

            List<Book> rows = [.. spec.Evaluate(Books)];
            if (rows.Count == 0)
                break;

            seen.AddRange(rows.Select(r => r.Id));
            after = rows[^1].Author is { } author ? author.Rank + (computed ? 1 : 0) : null;
        }

        // Books 1 and 4 share the null key, so one of them is skipped by any keyset; every other row must come once.
        seen.Distinct().Count().ShouldBe(seen.Count, $"rows repeated: {string.Join(",", seen)}");
        seen.ShouldContain(2);
        seen.ShouldContain(3);
        seen.Any(id => id is 1 or 4).ShouldBeTrue($"no book without an author was returned: {string.Join(",", seen)}");
    }

    // A key that reads a member of a value type on the way, one that reads a nullable value, and a string key,
    // ordered and paged in memory.

    [Fact]
    public void Evaluate_Should_Order_Keys_Through_A_Missing_Optional_Navigation_As_Null()
    {
        Spec.Query<Book>().OrderBy(b => b.Author!.Born.Year).Evaluate(Books).Select(b => b.Id).ShouldBe([1, 4, 3, 2]);
        Spec.Query<Book>().OrderBy(b => b.Author!.Bonus!.Value).Evaluate(Books).Select(b => b.Id).ShouldBe([1, 3, 4, 2]);
        Spec.Query<Book>().OrderByDescending(b => b.Author!.Name).Evaluate(Books).Select(b => b.Id).ShouldBe([2, 3, 1, 4]);
        Spec.Query<Book>().OrderBy(b => b.Author!.Name).Page(new KeysetPage(null, 2)).Evaluate(Books).Select(b => b.Id).ShouldBe([3, 2]);
    }

    // Keys whose value cannot be null although they mention an optional navigation: the navigation is tested by
    // the key itself, read inside a nested lambda, or the link is a captured value rather than a navigation.
    [Fact]
    public void Keys_That_Do_Not_Read_Through_A_Link_That_Can_Be_Null_Should_Count_As_Not_Null()
    {
        Author fallback = new() { Rank = 1 };

        Spec.Query<Book>().OrderBy(b => b.Author != null ? b.Author.Rank : 0).Page(new KeysetPage(null, 1)).Describe().ShouldNotContain("AFTER");
        Spec.Query<Book>().OrderBy(b => b.Author!.Bonus ?? 0).Page(new KeysetPage(null, 1)).Describe().ShouldNotContain("AFTER");
        Spec.Query<Book>().OrderBy(b => b.Related.Count(r => r.Author!.Rank > 0)).Page(new KeysetPage(null, 1)).Describe().ShouldNotContain("AFTER");
        Spec.Query<Book>().OrderBy(b => b.Id + fallback.Rank).Page(new KeysetPage(null, 1)).Describe().ShouldNotContain("AFTER");

        Spec.Query<Book>().OrderBy(b => b.Author != null ? b.Author.Rank : 0).Evaluate(Books).Select(b => b.Id).ShouldBe([1, 4, 3, 2]);
    }
}
