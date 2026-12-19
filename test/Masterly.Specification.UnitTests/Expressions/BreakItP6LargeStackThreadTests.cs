using Shouldly;

namespace Masterly.Specification.UnitTests;

/// <summary>
/// break-it pass 6, area logic-p5-fixes: recursion on StackGuard's large-stack thread itself. The first
/// evaluation compiles there, and the BCL compiler emits a long &amp;&amp; / || chain through
/// EmitExpressionAndBranch / EmitBranchLogical, a recursion that the BCL's own stack guard does not cover.
/// Sixteen megabytes hold about 95,000 operands of it. The shape is the one of
/// BreakItP5FirstEvaluationStackTests, five times longer. The overflow kills the test host.
/// </summary>
public class BreakItP6LargeStackThreadTests
{
    private sealed class Row
    {
        public int Id { get; set; }
    }

    private static readonly Row One = new() { Id = 1 };

    private static ISpecification<Row> AnyOf(int count) =>
        Specifications.AnyOf(Enumerable.Range(0, count).Select(id => Spec.Where<Row>(r => r.Id == id)).ToList());

    // Control: the tree-based features handle the specification.
    [Fact]
    public void Control_The_Chain_Is_Traced()
    {
        AnyOf(100000).Trace(One).IsSatisfied.ShouldBeTrue();
    }

    [Fact]
    public void First_IsSatisfiedBy_Of_100000_Operands_Should_Not_Overflow_The_Stack()
    {
        AnyOf(100000).IsSatisfiedBy(One).ShouldBeTrue();
    }
}
