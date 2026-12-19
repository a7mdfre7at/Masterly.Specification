using Shouldly;

namespace Masterly.Specification.UnitTests;

/// <summary>
/// Follow-ups of FQ6 and FQ7 (FQ8 to FQ12), in memory, with the values SQLite gives through EF Core: a chained
/// aggregate of a missing collection is taken over no rows (FQ8); Max, Min and Average of no rows are null (FQ9);
/// a nullable bool key can be sought (FQ10); <c>??</c> applies to a value read through a missing link (FQ11);
/// Contains and Queryable aggregates of a missing collection are taken over no rows (FQ12); the Count of a primitive
/// collection read through a missing link stays null. The nullability of the keys depends on a process-wide
/// AppContext switch that other tests flip, so these share the collection of the BI-3.8 coverage tests.
/// </summary>
[Collection(nameof(BreakItP5FixCoverageSortNullabilityCollection))]
public class BreakItFollowup2QueryFollowupTests
{
    private sealed class Author
    {
        public int? Bonus { get; init; }

        public bool Active { get; init; }

        public List<string> Tags { get; init; } = [];

        public List<int> Awards { get; init; } = [];

        public List<Book> Books { get; } = [];
    }

    private sealed class Book
    {
        public int Id { get; init; }

        public int Price { get; init; }

        public Author? Author { get; init; }
    }

    private static readonly List<Book> Books = Seed();

    // Ann has books 3 and 4, Bob book 2 and no tags or awards; books 1 and 5 have no author.
    private static List<Book> Seed()
    {
        Author ann = new() { Bonus = 5, Active = true, Tags = ["x", "y"], Awards = [4, 8] };
        Author bob = new();
        List<Book> books =
        [
            new() { Id = 1, Price = 4 },
            new() { Id = 2, Price = 7, Author = bob },
            new() { Id = 3, Price = -5, Author = ann },
            new() { Id = 4, Price = 3, Author = ann },
            new() { Id = 5, Price = 1 }
        ];
        ann.Books.AddRange([books[2], books[3]]);
        bob.Books.Add(books[1]);
        return books;
    }

    private static int[] Ids(QuerySpecification<Book> spec) => [.. spec.Evaluate(Books).Select(b => b.Id)];

    [Fact]
    public void A_Chained_Aggregate_Through_A_Missing_Optional_Navigation_Should_Be_Taken_Over_No_Rows()
    {
        Ids(Spec.Query<Book>().OrderBy(b => b.Author!.Books.Where(x => x.Price > 0).Count()).Page(new KeysetPage(null, 10))).ShouldBe([1, 5, 2, 3, 4]);
        Ids(Spec.Query<Book>().OrderBy(b => b.Author!.Books.Select(x => x.Price).Sum()).ThenBy(b => b.Id)).ShouldBe([3, 4, 1, 5, 2]);
    }

    [Fact]
    public void Max_And_Average_Of_No_Rows_Should_Be_Null()
    {
        Ids(Spec.Query<Book>().OrderBy(b => b.Author!.Awards.Max()).ThenBy(b => b.Id)).ShouldBe([1, 2, 5, 3, 4]);
        Ids(Spec.Query<Book>().OrderBy(b => b.Author!.Awards.Max()).Page(new KeysetPage(null, 10))).ShouldBe([3, 4]);
        Ids(Spec.Query<Book>().OrderByDescending(b => b.Author!.Awards.Average()).ThenBy(b => b.Id)).ShouldBe([3, 4, 1, 2, 5]);
    }

    [Fact]
    public void A_Nullable_Bool_Key_Should_Be_Sought_False_Before_True()
    {
        Ids(Spec.Query<Book>().OrderBy(b => b.Author!.Active).Page(new KeysetPage(false, 10))).ShouldBe([3, 4]);
        Ids(Spec.Query<Book>().OrderByDescending(b => b.Author!.Active).Page(new KeysetPage(true, 10))).ShouldBe([2, 1, 5]);
    }

    [Fact]
    public void A_Coalesce_Should_Apply_To_A_Value_Read_Through_A_Missing_Link() =>
        Ids(Spec.Query<Book>().OrderBy(b => b.Author!.Bonus ?? 0).ThenBy(b => b.Id)).ShouldBe([1, 2, 5, 3, 4]);

    [Fact]
    public void Contains_And_Queryable_Aggregates_Through_A_Missing_Optional_Navigation_Should_Be_Taken_Over_No_Rows()
    {
        Ids(Spec.Query<Book>().OrderBy(b => b.Author!.Tags.Contains("x")).ThenBy(b => b.Id)).ShouldBe([1, 2, 5, 3, 4]);
        Ids(Spec.Query<Book>().OrderBy(b => b.Author!.Books.AsQueryable().Count()).Page(new KeysetPage(null, 10))).ShouldBe([1, 5, 2, 3, 4]);
    }

    [Fact]
    public void The_Count_Of_A_Primitive_Collection_Through_A_Missing_Optional_Navigation_Should_Stay_Null()
    {
        Ids(Spec.Query<Book>().OrderBy(b => b.Author!.Tags.Count).ThenBy(b => b.Id)).ShouldBe([1, 5, 2, 3, 4]);
        Ids(Spec.Query<Book>().OrderBy(b => b.Author!.Tags.Count()).ThenBy(b => b.Id)).ShouldBe([1, 5, 2, 3, 4]);
    }
}
