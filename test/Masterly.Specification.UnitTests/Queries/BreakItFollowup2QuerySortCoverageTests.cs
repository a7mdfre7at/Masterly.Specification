using System.Collections;
using Shouldly;

namespace Masterly.Specification.UnitTests;

/// <summary>
/// Edge cases of the FQ6 and FQ7 fixes: keys that call a method, or read a Count, without being guarded as a call
/// on a link or as an aggregate of a collection. The nullability of the keys depends on a process-wide AppContext
/// switch that other tests flip, so these share the collection of the BI-3.8 coverage tests.
/// </summary>
[Collection(nameof(BreakItP5FixCoverageSortNullabilityCollection))]
public class BreakItFollowup2QuerySortCoverageTests
{
    private sealed class Tally
    {
        public int Count { get; init; }
    }

    private readonly struct Shelf : IEnumerable<int>
    {
        public int Count => 2;

        public IEnumerator<int> GetEnumerator() => Enumerable.Repeat(0, Count).GetEnumerator();

        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }

    private sealed class Author
    {
        public string Name { get; init; } = "";

        public Tally Stats { get; init; } = new();

        public List<Book> Books { get; } = [];
    }

    private sealed class Book
    {
        public int Id { get; init; }

        public int Price { get; init; }

        public int? Discount { get; init; }

        public Shelf Shelf { get; init; }

        public Author? Author { get; init; }
    }

    private static readonly List<Book> Books = Seed();

    // Ann has books 3 and 4, Bob book 2; books 1 and 5 have no author.
    private static List<Book> Seed()
    {
        Author ann = new() { Name = "Ann", Stats = new() { Count = 9 } };
        Author bob = new() { Name = "Bobby", Stats = new() { Count = 1 } };
        List<Book> books =
        [
            new() { Id = 1, Price = 4 },
            new() { Id = 2, Price = 7, Discount = 5, Author = bob },
            new() { Id = 3, Price = -5, Author = ann },
            new() { Id = 4, Price = 3, Author = ann },
            new() { Id = 5, Price = 1 }
        ];
        ann.Books.AddRange([books[2], books[3]]);
        bob.Books.Add(books[1]);
        return books;
    }

    private static int[] Ids(QuerySpecification<Book> spec) => [.. spec.Evaluate(Books).Select(b => b.Id)];

    // A Nullable<T> answers a call when it holds no value, and a captured object is not a link: neither makes the key nullable.
    [Fact]
    public void A_Call_On_A_Nullable_Value_Or_A_Captured_Object_Should_Not_Make_The_Key_Nullable()
    {
        string pivot = "abc";

        Spec.Query<Book>().OrderBy(b => b.Discount.GetValueOrDefault()).Page(new KeysetPage(null, 1)).Describe().ShouldNotContain("AFTER");
        Spec.Query<Book>().OrderBy(b => pivot.IndexOf('c') + b.Id).Page(new KeysetPage(null, 1)).Describe().ShouldNotContain("AFTER");

        Ids(Spec.Query<Book>().OrderBy(b => b.Discount.GetValueOrDefault()).ThenBy(b => b.Id)).ShouldBe([1, 3, 4, 5, 2]);
    }

    // A Count that is not a collection's is a value read through the link; a sum of a filtered collection plus a value
    // read through the link, or a count of a collection that is a value, still leaves the key null without the link,
    // as NULL + 0 is NULL in SQL.
    [Fact]
    public void Keys_Not_Taken_Over_No_Rows_Should_Stay_Null_Without_The_Link()
    {
        Ids(Spec.Query<Book>().OrderBy(b => b.Author!.Stats.Count).ThenBy(b => b.Id)).ShouldBe([1, 5, 2, 3, 4]);
        Ids(Spec.Query<Book>().OrderBy(b => b.Author!.Name.Length + b.Author!.Books.Where(x => x.Price > 0).Count()).ThenBy(b => b.Id))
            .ShouldBe([1, 5, 3, 4, 2]);
        Ids(Spec.Query<Book>().OrderBy(b => b.Author!.Name.Length + b.Shelf.Count).ThenBy(b => b.Id)).ShouldBe([1, 5, 3, 4, 2]);
    }
}
