using System.Linq.Expressions;
using Shouldly;

namespace Masterly.Specification.UnitTests;

/// <summary>
/// break-it follow-ups, composition lane (FC4, BI-6.18 follow-up): And / Or read a value reached through a cast or
/// an array element instead of assuming it may hold a query.
/// </summary>
public class BreakItFollowupCompositionComposeTests
{
    private sealed class Row
    {
        public int Id { get; set; }
    }

    [Fact]
    public void And_Should_Keep_The_First_Parameter_When_The_Second_Reads_A_List_Through_A_Cast()
    {
        List<int> list = [1, 2, 3];
        Expression<Func<Row, bool>> first = r => r.Id > 0;
        Expression<Func<Row, bool>> second = r => ((IEnumerable<int>)list).Contains(r.Id);

        Expression<Func<Row, bool>> combined = first.And(second);

        combined.Parameters[0].ShouldBeSameAs(first.Parameters[0]);
        combined.Compile()(new Row { Id = 2 }).ShouldBeTrue();
    }

    [Fact]
    public void And_Should_Keep_The_First_Parameter_When_The_Second_Reads_A_List_From_An_Array_Element()
    {
        IEnumerable<int>[] sets = [new List<int> { 1, 2, 3 }];
        Expression<Func<Row, bool>> first = r => r.Id > 0;
        Expression<Func<Row, bool>> second = r => sets[0].Contains(r.Id);

        Expression<Func<Row, bool>> combined = first.And(second);

        combined.Parameters[0].ShouldBeSameAs(first.Parameters[0]);
        combined.Compile()(new Row { Id = 4 }).ShouldBeFalse();
    }

    // An element that cannot be read (out of range, or at an index read from the row) is not read: it may hold a query.
    [Fact]
    public void And_Should_Not_Read_An_Array_Element_Out_Of_Range_Or_At_An_Index_From_The_Row()
    {
        IEnumerable<int>[] none = [];
        IEnumerable<int>[] sets = [new List<int> { 1 }];
        Expression<Func<Row, bool>> first = r => r.Id > 0;
        Expression<Func<Row, bool>> outOfRange = r => none[0].Contains(r.Id);
        Expression<Func<Row, bool>> fromRow = r => sets[r.Id - 1].Contains(r.Id);

        IEnumerable<int>[]? missing = null;
        Expression<Func<Row, bool>> nullArray = r => missing![0].Contains(r.Id);
        first.And(nullArray).Parameters[0].ShouldNotBeSameAs(first.Parameters[0]);
        first.And(outOfRange).Parameters[0].ShouldNotBeSameAs(first.Parameters[0]);
        Expression<Func<Row, bool>> combined = first.And(fromRow);
        combined.Compile()(new Row { Id = 1 }).ShouldBeTrue();
    }

    // A numeric conversion is not read through: only casts between reference types and boxing are.
    [Fact]
    public void And_Should_Keep_The_First_Parameter_When_The_Second_Passes_A_Converted_Number()
    {
        List<long> ids = [1, 2, 3];
        int two = 2;
        Expression<Func<Row, bool>> first = r => r.Id > 0;
        Expression<Func<Row, bool>> second = r => ids.Contains((long)two) && r.Id < 10;

        Expression<Func<Row, bool>> combined = first.And(second);

        combined.Parameters[0].ShouldBeSameAs(first.Parameters[0]);
        combined.Compile()(new Row { Id = 1 }).ShouldBeTrue();
    }

    // A query reached through a cast still takes fresh parameters once; the next operand passing it reuses them,
    // because the query can now be read and does not declare them, which keeps a fold linear.
    [Fact]
    public void Or_Fold_Should_Reuse_Its_Parameters_When_Operands_Pass_A_Query_Through_A_Cast()
    {
        IQueryable<int> ids = new[] { 1, 2, 3 }.AsQueryable();
        Expression<Func<Row, bool>> first = r => r.Id < 0;
        Expression<Func<Row, bool>> second = r => ((IEnumerable<int>)ids).Contains(r.Id);
        Expression<Func<Row, bool>> third = r => ((IEnumerable<int>)ids).Contains(r.Id + 10);

        Expression<Func<Row, bool>> once = first.Or(second);
        Expression<Func<Row, bool>> twice = once.Or(third);

        once.Parameters[0].ShouldNotBeSameAs(first.Parameters[0]);
        twice.Parameters[0].ShouldBeSameAs(once.Parameters[0]);
        twice.Compile()(new Row { Id = 2 }).ShouldBeTrue();
    }

    [Fact]
    public void Or_Fold_Should_Reuse_Its_Parameters_When_Operands_Pass_A_Query_From_An_Array_Element()
    {
        IEnumerable<int>[] sets = [new[] { 1, 2, 3 }.AsQueryable()];
        Expression<Func<Row, bool>> first = r => r.Id < 0;
        Expression<Func<Row, bool>> second = r => sets[0].Contains(r.Id);
        Expression<Func<Row, bool>> third = r => sets[0].Contains(r.Id + 10);

        Expression<Func<Row, bool>> once = first.Or(second);
        Expression<Func<Row, bool>> twice = once.Or(third);

        once.Parameters[0].ShouldNotBeSameAs(first.Parameters[0]);
        twice.Parameters[0].ShouldBeSameAs(once.Parameters[0]);
        twice.Compile()(new Row { Id = 2 }).ShouldBeTrue();
    }
}
