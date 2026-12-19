using Shouldly;

namespace Masterly.Specification.UnitTests;

/// <summary>
/// Follow-ups FQ13 and FQ14, in memory, with the values SQLite gives through EF Core: a comparison or a bool method
/// through a missing link has the value C# gives it with the values read through the link null, and is not a
/// nullable key (FQ13); a bool value read through the link is null, and NOT, AND and OR follow SQL's three-valued
/// logic; a conditional whose test is not true takes its else branch (FQ14). The nullability of the keys depends on a
/// process-wide AppContext switch that other tests flip, so these share the collection of the BI-3.8 coverage tests.
/// </summary>
[Collection(nameof(BreakItP5FixCoverageSortNullabilityCollection))]
public class BreakItFollowup2QueryPredicateTests
{
    private sealed class Author
    {
        public string Name { get; init; } = "";

        public int? Bonus { get; init; }

        public bool Active { get; init; }

        public int Rank { get; init; }
    }

    private sealed class Book
    {
        public int Id { get; init; }

        public List<string> Tags { get; init; } = [];

        public Author? Author { get; init; }
    }

    private static readonly Author Ann = new() { Name = "Ann", Bonus = 5, Active = true, Rank = 10 };
    private static readonly Author Bob = new() { Name = "Bob", Rank = 3 };

    private static readonly List<Book> Books =
    [
        new() { Id = 1, Tags = ["x"] },
        new() { Id = 2, Author = Bob },
        new() { Id = 3, Author = Ann },
        new() { Id = 4 }
    ];

    private static int[] Ids(QuerySpecification<Book> spec) => [.. spec.Evaluate(Books).Select(b => b.Id)];

    [Fact]
    public void A_Bool_Predicate_Through_A_Missing_Link_Should_Be_False_Or_True_As_In_Csharp_And_Not_Nullable()
    {
        Spec.Query<Book>().OrderBy(b => b.Author!.Rank > 5).Page(new KeysetPage(null, 1)).Describe().ShouldNotContain("AFTER");

        Ids(Spec.Query<Book>().OrderBy(b => b.Author!.Name.StartsWith("B")).ThenBy(b => b.Id)).ShouldBe([1, 3, 4, 2]);
        Ids(Spec.Query<Book>().OrderBy(b => b.Author!.Bonus == null).ThenBy(b => b.Id)).ShouldBe([3, 1, 2, 4]);
        Ids(Spec.Query<Book>().OrderBy(b => b.Author!.Rank > 5).Page(new KeysetPage(false, 10))).ShouldBe([3]);
    }

    [Fact]
    public void A_Bool_Value_Through_A_Missing_Link_Should_Follow_Three_Valued_Logic()
    {
        Spec.Query<Book>().OrderBy(b => !b.Author!.Active || b.Author!.Rank > 100).Page(new KeysetPage(null, 1)).Describe().ShouldContain("AFTER");

        Ids(Spec.Query<Book>().OrderBy(b => !b.Author!.Active || b.Author!.Rank > 100).ThenBy(b => b.Id)).ShouldBe([1, 4, 3, 2]);
        Ids(Spec.Query<Book>().OrderBy(b => b.Author!.Active || b.Author!.Bonus == null).ThenBy(b => b.Id)).ShouldBe([1, 2, 3, 4]);
    }

    [Fact]
    public void A_Conditional_Whose_Test_Reads_Through_A_Missing_Link_Should_Take_The_Else_Branch()
    {
        Ids(Spec.Query<Book>().OrderBy(b => b.Author!.Rank > 0 ? 1 : 2).ThenBy(b => b.Id)).ShouldBe([2, 3, 1, 4]);
        Ids(Spec.Query<Book>().OrderBy(b => b.Author!.Active ? 1 : 2).ThenBy(b => b.Id)).ShouldBe([3, 1, 2, 4]);
        Ids(Spec.Query<Book>().OrderBy(b => b.Author!.Rank > 5 ? (b.Author!.Name.StartsWith("A") ? 1 : 2) : 3).ThenBy(b => b.Id)).ShouldBe([3, 1, 2, 4]);
    }

    // && and || still stop at their left side when it decides, as the key relies on.
    [Fact]
    public void Logical_Operators_Should_Still_Short_Circuit() =>
        Ids(Spec.Query<Book>().OrderBy(b => b.Tags.Count > 0 && b.Tags[0] == "x").ThenBy(b => b.Id)).ShouldBe([2, 3, 4, 1]);
}
