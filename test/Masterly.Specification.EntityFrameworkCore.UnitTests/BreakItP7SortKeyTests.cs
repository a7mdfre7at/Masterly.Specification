namespace Masterly.Specification.EntityFrameworkCore.UnitTests;

/// <summary>
/// break-it p7 (query-sort-keys): one failing test per defect. Every test orders or pages the same rows on SQLite and
/// in memory (Evaluate over the loaded rows) and expects the two to agree, as the README's Keyset section claims.
/// Books 1, 5 and 7 have no author; books 1 and 3 have no Bonus.
/// </summary>
public sealed class BreakItP7SortKeyTests : IDisposable
{
    private readonly P7Library _library = new();

    public void Dispose() => _library.Dispose();

    // F1: Nullable<T>.HasValue is IS NOT NULL in SQL, never unknown. No navigation is involved.
    [Fact]
    public void F1a_Not_HasValue_Key_Should_Order_In_Memory_As_On_Sqlite() =>
        _library.MemoryOrder(b => !b.Bonus.HasValue).ShouldBe(_library.DbOrder(b => !b.Bonus.HasValue));

    [Fact]
    public void F1b_Not_HasValue_Conditional_Key_Should_Not_Throw_In_Memory() =>
        _library.MemoryOrder(b => !b.Bonus.HasValue ? -1 : b.Bonus.Value)
            .ShouldBe(_library.DbOrder(b => !b.Bonus.HasValue ? -1 : b.Bonus.Value));

    [Fact]
    public void F1c_Not_HasValue_Key_Should_Seek_In_Memory_As_On_Sqlite() =>
        _library.MemoryAfter(b => !b.Bonus.HasValue, false).ShouldBe(_library.DbAfter(b => !b.Bonus.HasValue, false));

    [Fact]
    public void F1d_Not_HasValue_Conditional_Key_Should_Order_In_Memory_As_On_Sqlite() =>
        _library.MemoryOrder(b => !b.Bonus.HasValue ? 1 : 0).ShouldBe(_library.DbOrder(b => !b.Bonus.HasValue ? 1 : 0));

    // The key is never null on either side, so KeysetPage(After: null) should be the first page.
    [Fact]
    public void F1e_HasValue_Key_First_Keyset_Page_Descending_Should_Hold_The_Rows() =>
        _library.DbAfter(b => b.Bonus.HasValue, null, descending: true).ShouldBe([1, 2, 3, 4, 5, 6, 7]);

    // F2: a NOT test that is not true does not prove its operand true: the operand can be unknown.
    [Fact]
    public void F2a_Else_Branch_Of_A_Negated_Bool_Test_Should_Not_Throw_In_Memory() =>
        _library.MemoryOrder(b => !b.Author!.Active ? 0 : b.Author.Rank)
            .ShouldBe(_library.DbOrder(b => !b.Author!.Active ? 0 : b.Author.Rank));

    // SQLite orders descending 3,4 (10), 2 (0), 6 (-4), then the NULL rows 1,5,7: they sort after -4.
    [Fact]
    public void F2b_Else_Branch_Of_A_Negated_Bool_Test_Should_Reach_The_Null_Rows_On_Sqlite()
    {
        _library.DbOrder(b => !b.Author!.Active ? 0 : b.Author.Rank, descending: true).ShouldBe([3, 4, 2, 6, 1, 5, 7]);
        _library.DbAfter(b => !b.Author!.Active ? 0 : b.Author.Rank, -4, descending: true).ShouldBe([1, 5, 7]);
    }

    // F3: a test that holds ?? over a missing link, with a branch that reads the link.
    [Fact]
    public void F3_Coalesce_In_A_Test_With_A_Branch_That_Reads_The_Link_Should_Not_Throw_In_Memory() =>
        _library.MemoryOrder(b => (b.Author!.Bonus ?? 0) > 0 ? b.Author.Rank : 0)
            .ShouldBe(_library.DbOrder(b => (b.Author!.Bonus ?? 0) > 0 ? b.Author.Rank : 0));

    // F4: an aggregate over no rows inside a conditional test.
    [Fact]
    public void F4a_Count_Of_A_Missing_Collection_In_A_Test_Should_Be_Zero_In_Memory() =>
        _library.MemoryOrder(b => b.Author!.Books.Count == 0 ? 1 : 2).ShouldBe(_library.DbOrder(b => b.Author!.Books.Count == 0 ? 1 : 2));

    [Fact]
    public void F4b_All_Of_A_Missing_Collection_In_A_Test_Should_Be_True_In_Memory() =>
        _library.MemoryOrder(b => b.Author!.Awards.All(a => a.Points > 100) ? 1 : 2)
            .ShouldBe(_library.DbOrder(b => b.Author!.Awards.All(a => a.Points > 100) ? 1 : 2));

    // F5: operations that EF Core translates with COALESCE have a value without the link.
    [Fact]
    public void F5a_GetValueOrDefault_Through_A_Missing_Link_Should_Order_In_Memory_As_On_Sqlite() =>
        _library.MemoryOrder(b => b.Author!.Bonus.GetValueOrDefault()).ShouldBe(_library.DbOrder(b => b.Author!.Bonus.GetValueOrDefault()));

    [Fact]
    public void F5b_String_Concatenation_Through_A_Missing_Link_Should_Order_In_Memory_As_On_Sqlite() =>
        _library.MemoryOrder(b => b.Title + b.Author!.Name).ShouldBe(_library.DbOrder(b => b.Title + b.Author!.Name));

    [Fact]
    public void F5c_GetValueOrDefault_Through_A_Missing_Link_Should_Seek_In_Memory_As_On_Sqlite() =>
        _library.MemoryAfter(b => b.Author!.Bonus.GetValueOrDefault(), -2).ShouldBe(_library.DbAfter(b => b.Author!.Bonus.GetValueOrDefault(), -2));

    // F5 (continued): an element or aggregate of no rows that the database gives a value.
    [Fact]
    public void F5d_FirstOrDefault_Through_A_Missing_Link_Should_Order_In_Memory_As_On_Sqlite() =>
        _library.MemoryOrder(b => b.Author!.Awards.Select(a => a.Points).FirstOrDefault())
            .ShouldBe(_library.DbOrder(b => b.Author!.Awards.Select(a => a.Points).FirstOrDefault()));

    [Fact]
    public void F5e_Count_On_The_Right_Of_Coalesce_Should_Order_In_Memory_As_On_Sqlite() =>
        _library.MemoryOrder(b => b.Author!.Bonus ?? b.Author!.Books.Count).ShouldBe(_library.DbOrder(b => b.Author!.Bonus ?? b.Author!.Books.Count));

    // F6: Equals is an equality, true between two nulls, not a method that is false without the link.
    [Fact]
    public void F6a_Equals_Null_Through_A_Missing_Link_Should_Order_In_Memory_As_On_Sqlite() =>
        _library.MemoryOrder(b => b.Author!.Bonus.Equals(null)).ShouldBe(_library.DbOrder(b => b.Author!.Bonus.Equals(null)));

    [Fact]
    public void F6b_Equals_Of_Two_Missing_Values_Should_Order_In_Memory_As_On_Sqlite() =>
        _library.MemoryOrder(b => b.Author!.Nick!.Equals(b.Editor!.Nick)).ShouldBe(_library.DbOrder(b => b.Author!.Nick!.Equals(b.Editor!.Nick)));

    [Fact]
    public void F6c_Non_Short_Circuit_And_Should_Order_In_Memory_As_On_Sqlite()
    {
        Assert.SkipUnless(Environment.Version.Major >= 10, "EF Core 10 and 11 send & as AND");
        _library.MemoryOrder(b => b.Author!.Active & b.Flag).ShouldBe(_library.DbOrder(b => b.Author!.Active & b.Flag));
    }

    // F9: a nested lambda that reads the missing navigation of its own row.
    [Fact]
    public void F9_Nested_Lambda_Reading_Its_Own_Missing_Navigation_Should_Not_Throw_In_Memory() =>
        _library.MemoryOrder(b => b.Reviews.Sum(r => r.Reviewer!.Rank)).ShouldBe(_library.DbOrder(b => b.Reviews.Sum(r => r.Reviewer!.Rank)));

    // F2 (second place): an equality against a side that hides a link inside ?? is taken as proof of the other side's link.
    [Fact]
    public void F2c_Equality_Against_A_Coalesce_That_Reads_A_Link_Should_Not_Throw_In_Memory() =>
        _library.MemoryOrder(b => b.Author!.Rank == (b.Bonus ?? b.Editor!.Rank) ? b.Author.Name : "z")
            .ShouldBe(_library.DbOrder(b => b.Author!.Rank == (b.Bonus ?? b.Editor!.Rank) ? b.Author.Name : "z"));

    // F8: a cast of a Nullable<T> to T reads its value, as Nullable<T>.Value does, and is NULL in SQL without one.
    // Bob (book 2) exists and has no Bonus.
    [Fact]
    public void F8a_Cast_Of_A_Nullable_Through_A_Link_Should_Not_Throw_In_Memory() =>
        _library.MemoryOrder(b => (int)b.Author!.Bonus!).ShouldBe(_library.DbOrder(b => (int)b.Author!.Bonus!));

    // SQLite orders descending 6 (9), 2 (3), 7 (2), 4 (0), 5 (-1), then the NULL rows 1,3: they sort after -1.
    [Fact]
    public void F8b_Cast_Of_A_Nullable_Column_Should_Reach_The_Null_Rows_On_Sqlite()
    {
        _library.DbOrder(b => (int)b.Bonus!, descending: true).ShouldBe([6, 2, 7, 4, 5, 1, 3]);
        _library.DbAfter(b => (int)b.Bonus!, -1, descending: true).ShouldBe([1, 3]);
    }
}
