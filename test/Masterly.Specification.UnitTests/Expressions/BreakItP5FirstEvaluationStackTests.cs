using Shouldly;

namespace Masterly.Specification.UnitTests;

/// <summary>
/// break-it pass 5, area logic-p4-fixes: the first evaluation compiles on a dedicated large-stack thread, but
/// SpanCallNormalizer.NormalizeNullSafe, an unguarded ExpressionVisitor, still walks the whole expression on
/// the caller's stack before the hop. A chain the tree-based features handle overflows there, which kills
/// the test host. Run one test at a time.
/// </summary>
public class BreakItP5FirstEvaluationStackTests
{
    private const int Operands = 20000;

    private sealed class Row
    {
        public int Id { get; set; }
    }

    private static readonly Row One = new() { Id = 1 };

    // An "id is one of" filter built from a list, as BreakItP4PoolCompileTests builds it.
    private static ISpecification<Row> AnyOf(int count) =>
        Specifications.AnyOf(Enumerable.Range(0, count).Select(id => Spec.Where<Row>(r => r.Id == id)).ToList());

    // Control: the specification builds its expression, and the tree-based features handle it.
    [Fact]
    public void Control_The_Chain_Builds_Its_Expression_And_Is_Traced()
    {
        ISpecification<Row> spec = AnyOf(Operands);

        spec.ToExpression().ShouldNotBeNull();
        spec.Trace(One).IsSatisfied.ShouldBeTrue();
        spec.Describe().ShouldContain(" OR ");
    }

    [Fact]
    public void First_IsSatisfiedBy_Of_A_Long_Chain_Should_Not_Overflow_The_Stack()
    {
        AnyOf(Operands).IsSatisfiedBy(One).ShouldBeTrue();
    }

    [Fact]
    public void First_Cached_Evaluation_Of_A_Long_Chain_Should_Not_Overflow_The_Stack()
    {
        AnyOf(Operands).Cached().IsSatisfiedBy(One).ShouldBeTrue();
    }

    [Fact]
    public void Evaluate_Of_A_Long_Chain_Should_Not_Overflow_The_Stack()
    {
        AnyOf(Operands).Evaluate(One).IsSatisfied.ShouldBeTrue();
    }

    // A thread with the 512 KB stack that 64-bit IIS gives its threads: the limit is below 8000 operands.
    [Fact]
    public void First_IsSatisfiedBy_On_A_512KB_Thread_Should_Not_Overflow_The_Stack()
    {
        bool satisfied = false;
        Thread thread = new(() => satisfied = AnyOf(8000).IsSatisfiedBy(One), 512 * 1024);
        thread.Start();
        thread.Join();

        satisfied.ShouldBeTrue();
    }
}
