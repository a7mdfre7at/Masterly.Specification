using Shouldly;

namespace Masterly.Specification.UnitTests;

/// <summary>
/// Break-it follow-ups FQ6 and FQ7, in memory: a sort key that calls a method on a value read through a link that
/// can be null is null when the link is missing (FQ6), and an aggregate of a collection read through a missing
/// optional navigation is what SQL gives for no rows (FQ7): 0 for a count or a sum, false for Any, true for All,
/// null for Max, Min and Average. The nullability of the keys depends on a process-wide AppContext switch that other
/// tests flip, so these share the collection of the BI-3.8 coverage tests.
/// </summary>
[Collection(nameof(BreakItP5FixCoverageSortNullabilityCollection))]
public class BreakItFollowup2QuerySortTests
{
    private sealed class Author
    {
        public string Name { get; init; } = "";

        public string? Nickname { get; init; }

        public List<Book> Books { get; } = [];

        public string GetName() => Name;
    }

    private sealed class Book
    {
        public int Id { get; init; }

        public int Price { get; init; }

        public Author? Author { get; init; }
    }

    private static readonly List<Book> Books = Seed();

    // Ann has books 3 and 4, Bob book 2 and no nickname; books 1 and 5 have no author.
    private static List<Book> Seed()
    {
        Author ann = new() { Name = "Ann", Nickname = " an " };
        Author bob = new() { Name = "Bobby" };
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
    public void Evaluate_Should_Order_A_Key_That_Calls_A_Method_On_A_Missing_Link_As_Null()
    {
        Ids(Spec.Query<Book>().OrderBy(b => b.Author!.GetName().Length).ThenBy(b => b.Id)).ShouldBe([1, 5, 3, 4, 2]);
        Ids(Spec.Query<Book>().OrderByDescending(b => b.Author!.GetName().Length).ThenBy(b => b.Id)).ShouldBe([2, 3, 4, 1, 5]);
        Ids(Spec.Query<Book>().OrderBy(b => b.Author!.GetName()).ThenBy(b => b.Id)).ShouldBe([1, 5, 3, 4, 2]);
        Ids(Spec.Query<Book>().OrderBy(b => b.Author!.Nickname!.Trim().Length).ThenBy(b => b.Id)).ShouldBe([1, 2, 5, 3, 4]);
    }

    [Fact]
    public void Keyset_Paging_In_Memory_Should_Seek_A_Key_That_Calls_A_Method_On_A_Missing_Link()
    {
        Ids(Spec.Query<Book>().OrderBy(b => b.Author!.GetName().Length).Page(new KeysetPage(null, 10))).ShouldBe([3, 4, 2]);
        Ids(Spec.Query<Book>().OrderBy(b => b.Author!.GetName().Length).Page(new KeysetPage(3, 10))).ShouldBe([2]);
        Ids(Spec.Query<Book>().OrderBy(b => b.Author!.Nickname!.Trim()).Page(new KeysetPage(null, 10))).ShouldBe([3, 4]);
    }

    [Fact]
    public void Evaluate_Should_Order_An_Aggregate_Through_A_Missing_Optional_Navigation_As_Sql_Does()
    {
        Ids(Spec.Query<Book>().OrderBy(b => b.Author!.Books.Sum(x => x.Price)).ThenBy(b => b.Id)).ShouldBe([3, 4, 1, 5, 2]);
        Ids(Spec.Query<Book>().OrderBy(b => b.Author!.Books.Any(x => x.Price > 5)).ThenBy(b => b.Id)).ShouldBe([1, 3, 4, 5, 2]);
        Ids(Spec.Query<Book>().OrderBy(b => b.Author!.Books.All(x => x.Price > 0)).ThenBy(b => b.Id)).ShouldBe([3, 4, 1, 2, 5]);
        Ids(Spec.Query<Book>().OrderByDescending(b => b.Author!.Books.Max(x => x.Price)).ThenBy(b => b.Id)).ShouldBe([2, 3, 4, 1, 5]);
    }

    [Fact]
    public void Keyset_Paging_In_Memory_Should_Seek_An_Aggregate_Through_A_Missing_Optional_Navigation_As_Sql_Does()
    {
        Ids(Spec.Query<Book>().OrderBy(b => b.Author!.Books.Count).Page(new KeysetPage(null, 10))).ShouldBe([1, 5, 2, 3, 4]);
        Ids(Spec.Query<Book>().OrderBy(b => b.Author!.Books.Count).Page(new KeysetPage(0, 10))).ShouldBe([2, 3, 4]);
        Ids(Spec.Query<Book>().OrderBy(b => b.Author!.Books.Sum(x => x.Price)).Page(new KeysetPage(-2, 10))).ShouldBe([1, 5, 2]);
    }
}
