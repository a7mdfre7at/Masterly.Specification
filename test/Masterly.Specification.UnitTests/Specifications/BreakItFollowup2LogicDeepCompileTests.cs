using Shouldly;

namespace Masterly.Specification.UnitTests;

/// <summary>
/// break-it follow-up FL8: a chain that alternates And and Or at every step cannot be grouped like a run of one
/// operator (FL7), so its expression is as deep as it is long, and compiling about 95,000 operands overflowed
/// StackGuard's 16 MB thread in the expression compiler's unguarded branch recursion (EmitExpressionAndBranch),
/// killing the test host.
/// </summary>
public class BreakItFollowup2LogicDeepCompileTests
{
    private const int Operands = 100000;

    private sealed class Row
    {
        public int Id { get; set; }
    }

    private static ISpecification<Row> Leaf(int id) => Spec.Where<Row>(r => r.Id == id);

    // ((((r0 || r1) && r2) || r3) && r4) ...: true for the last operand, which is joined with Or.
    private static ISpecification<Row> Alternating()
    {
        ISpecification<Row> spec = Leaf(0);
        for (int i = 1; i < Operands; i++)
            spec = i % 2 == 0 ? spec.And(Leaf(i)) : spec.Or(Leaf(i));

        return spec;
    }

    [Fact]
    public void First_IsSatisfiedBy_Of_An_Alternating_Chain_Of_100000_Operands_Should_Not_Overflow_The_Stack()
    {
        ISpecification<Row> spec = Alternating();

        spec.IsSatisfiedBy(new Row { Id = Operands - 1 }).ShouldBeTrue();
        spec.IsSatisfiedBy(new Row { Id = -1 }).ShouldBeFalse();
    }

    [Fact]
    public void Compile_Of_An_Alternating_Chain_Of_100000_Operands_Should_Not_Overflow_The_Stack()
    {
        Func<Row, bool> compiled = Alternating().Compile();

        compiled(new Row { Id = Operands - 1 }).ShouldBeTrue();
        compiled(new Row { Id = -1 }).ShouldBeFalse();
    }

    [Fact]
    public void Cached_Of_An_Alternating_Chain_Of_100000_Operands_Should_Not_Overflow_The_Stack()
    {
        CachedSpecification<Row> cached = Alternating().Cached();

        cached.IsSatisfiedBy(new Row { Id = Operands - 1 }).ShouldBeTrue();
        cached.IsSatisfiedBy(new Row { Id = -1 }).ShouldBeFalse();
    }
}
