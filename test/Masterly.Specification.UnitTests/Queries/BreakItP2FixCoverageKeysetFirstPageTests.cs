using Shouldly;

namespace Masterly.Specification.UnitTests;

/// <summary>
/// Break-it pass 2 fix (BI-2.4): which keys treat <c>KeysetPage(After: null)</c> as the first page.
/// </summary>
public class BreakItP2FixCoverageKeysetFirstPageTests
{
    private sealed class Player
    {
        public int Id { get; init; }
        public required string Name { get; init; }
        public string? Nick { get; init; }
    }

    private static List<Player> Players() =>
    [
        new() { Id = 1, Name = "Ann", Nick = null },
        new() { Id = 2, Name = "Ben", Nick = "b" },
        new() { Id = 3, Name = "Cid", Nick = "c" }
    ];

    [Fact]
    public void First_Keyset_Page_Of_A_Descending_Non_Nullable_String_Property_Should_Hold_The_First_Items()
    {
        Spec.Query<Player>().OrderByDescending(p => p.Name).Page(new KeysetPage(null, 2))
            .Evaluate(Players()).Select(p => p.Id).ShouldBe([3, 2]);
    }

    [Fact]
    public void Keyset_Page_After_Null_Of_A_Nullable_String_Property_Should_Skip_The_Null_Key()
    {
        Spec.Query<Player>().OrderBy(p => p.Nick).Page(new KeysetPage(null, 5))
            .Evaluate(Players()).Select(p => p.Id).ShouldBe([2, 3]);
    }

    [Fact]
    public void Keyset_Page_After_Null_Of_A_Computed_String_Key_Should_Skip_The_Null_Key()
    {
        Spec.Query<Player>().OrderBy(p => p.Nick ?? null).Page(new KeysetPage(null, 5))
            .Evaluate(Players()).Select(p => p.Id).ShouldBe([2, 3]);
    }
}
