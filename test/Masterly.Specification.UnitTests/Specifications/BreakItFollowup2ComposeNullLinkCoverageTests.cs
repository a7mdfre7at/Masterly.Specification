using System.Linq.Expressions;
using Shouldly;

namespace Masterly.Specification.UnitTests;

/// <summary>Composing reads the values an operand captures; a chain of fields that meets null is left as written.</summary>
public class BreakItFollowup2ComposeNullLinkCoverageTests
{
    private sealed class Row
    {
        public int Id { get; set; }
    }

    private sealed class Link
    {
        public Link? Next;
        public int Id;
    }

    [Fact]
    public void And_Should_Keep_An_Operand_That_Reads_A_Field_Of_A_Captured_Null()
    {
        Link head = new() { Id = 1 };
        IQueryable<int> ids = new[] { 1 }.AsQueryable();
        Expression<Func<Row, bool>> merged = ((Expression<Func<Row, bool>>)(r => r.Id >= 0)).And(r => ids.Any());

        Func<Row, bool> composed = merged.And(r => head.Next != null && head.Next.Id == r.Id).Compile();

        composed(new Row { Id = 7 }).ShouldBeFalse();
        head.Next = new() { Id = 7 };
        composed(new Row { Id = 7 }).ShouldBeTrue();
    }
}
