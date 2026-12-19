using System.Linq.Expressions;
using Shouldly;

namespace Masterly.Specification.UnitTests;

/// <summary>
/// A static bool method used as a conditional test proves no link present (FQ15), so a branch it guards that reads the
/// link makes the key nullable. Shares the collection of the tests that flip the process-wide nullability switch.
/// </summary>
[Collection(nameof(BreakItP5FixCoverageSortNullabilityCollection))]
public class BreakItFollowup2QueryStaticTestCoverageTests
{
    private sealed class Author
    {
        public string Name { get; init; } = string.Empty;

        public int Rank { get; init; }
    }

    private sealed class Book
    {
        public int Id { get; init; }

        public Author? Author { get; init; }
    }

    [Fact]
    public void A_Branch_Guarded_By_A_Static_Method_Should_Make_The_Key_Nullable()
    {
        List<Book> books =
        [
            new() { Id = 1, Author = new() { Name = "Ann", Rank = 10 } },
            new() { Id = 2 },
            new() { Id = 3, Author = new() { Name = "Bob", Rank = 3 } }
        ];
        Expression<Func<Book, int>> key = b => string.IsNullOrEmpty(b.Author!.Name) ? 0 : b.Author.Rank;

        Spec.Query<Book>().OrderBy(key).Page(new KeysetPage(null, 1)).Describe().ShouldContain("AFTER");
        Spec.Query<Book>().OrderBy(key).Evaluate(books).Select(b => b.Id).ShouldBe([2, 3, 1]);
    }
}
