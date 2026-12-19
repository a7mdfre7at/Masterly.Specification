using System.Linq.Expressions;
using Shouldly;

namespace Masterly.Specification.UnitTests;

/// <summary>
/// break-it follow-up FL7 (BI-6.16 remainder): All / AnyOf join their operands as a balanced tree, but a chain built one
/// operand at a time with .And / .Or or the fluent builder stayed left-deep, and the first IsSatisfiedBy of about 95,000
/// operands overflowed StackGuard's 16 MB thread in the expression compiler's emit recursion (killing the test host).
/// Run one test at a time.
/// </summary>
public class BreakItFollowupLogicLongRunTests
{
    // The size of BreakItP6LargeStackThreadTests.
    private const int Operands = 100000;

    private sealed class Row
    {
        public int Id { get; set; }
    }

    private static ISpecification<Row> Leaf(int id) => Spec.Where<Row>(r => r.Id == id);

    private static int LeftDepth(Expression body, ExpressionType junction)
    {
        int depth = 0;
        while (body is BinaryExpression binary && binary.NodeType == junction)
        {
            depth++;
            body = binary.Left;
        }

        return depth;
    }

    // Control: a chain of a thousand operands keeps the left-deep expression it always had.
    [Fact]
    public void Control_A_Chain_Of_1000_Operands_Stays_Left_Deep()
    {
        ISpecification<Row> spec = Leaf(0);
        for (int i = 1; i < 1000; i++)
            spec = spec.Or(Leaf(i));

        LeftDepth(spec.ToExpression().Body, ExpressionType.OrElse).ShouldBe(999);
        spec.IsSatisfiedBy(new Row { Id = 999 }).ShouldBeTrue();
    }

    [Fact]
    public void First_IsSatisfiedBy_Of_An_Or_Chain_Of_100000_Operands_Should_Not_Overflow_The_Stack()
    {
        ISpecification<Row> spec = Leaf(0);
        for (int i = 1; i < Operands; i++)
            spec = spec.Or(Leaf(i));

        spec.IsSatisfiedBy(new Row { Id = Operands - 1 }).ShouldBeTrue();
        spec.IsSatisfiedBy(new Row { Id = -1 }).ShouldBeFalse();
    }

    [Fact]
    public void First_IsSatisfiedBy_Of_A_Builder_And_Chain_Of_100000_Operands_Should_Not_Overflow_The_Stack()
    {
        SpecificationBuilder<Row> builder = Spec.For<Row>().Where(r => r.Id >= 0);
        for (int i = 1; i < Operands; i++)
        {
            int excluded = -i;
            builder.And(r => r.Id != excluded);
        }

        ISpecification<Row> spec = builder.Build();

        spec.IsSatisfiedBy(new Row { Id = 1 }).ShouldBeTrue();
        spec.IsSatisfiedBy(new Row { Id = -5 }).ShouldBeFalse();
    }
}
