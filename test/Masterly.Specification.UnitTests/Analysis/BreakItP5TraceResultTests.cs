using Shouldly;

namespace Masterly.Specification.UnitTests;

/// <summary>
/// break-it pass 5, area logic-p4-fixes: Trace of a deep specification returns, but the trace it returns
/// cannot be read. GetCauses, GetFailureReasons, ToString and ToMermaid recurse over the trace with no stack
/// guard and overflow the stack, which kills the test host. Run one test at a time.
/// </summary>
public class BreakItP5TraceResultTests
{
    // The depth the pass-3 and pass-4 pool tests use (BreakItP4PoolCompileTests.Depth).
    private const int Operands = 5000;

    private sealed class Row
    {
        public int Id { get; set; }
    }

    private static readonly Row One = new() { Id = 1 };

    // Every leaf fails for Id = 1, so the alternating chain fails as a whole.
    private static ISpecification<Row> FailingLeaf(int i)
    {
        int id = -i - 1;
        return Spec.Where<Row>(r => r.Id == id);
    }

    // What the fluent builder produces: ((a OR b) AND c) OR d ...
    private static ISpecification<Row> AlternatingChain(int operands)
    {
        ISpecification<Row> spec = FailingLeaf(0);
        for (int i = 1; i < operands; i++)
            spec = i % 2 == 0 ? spec.And(FailingLeaf(i)) : spec.Or(FailingLeaf(i));

        return spec;
    }

    private static SpecificationTrace DeepTrace()
    {
        ISpecification<Row> spec = AlternatingChain(Operands);

        // The specification evaluates, and Trace itself returns (what pass 4 fixed).
        spec.IsSatisfiedBy(One).ShouldBeFalse();
        SpecificationTrace trace = spec.Trace(One);
        trace.IsSatisfied.ShouldBeFalse();
        return trace;
    }

    // Control: the trace is produced, and the members that do not recurse on the call stack work.
    [Fact]
    public void Control_Trace_Of_A_Deep_Chain_Is_Produced()
    {
        SpecificationTrace trace = DeepTrace();

        trace.HasErrors.ShouldBeFalse();
        trace.DescendantsAndSelf().Count(static t => t.Node.IsLeaf).ShouldBe(Operands);
    }

    // Control: the same calls on a chain of the size the pass-4 shape tests use.
    [Fact]
    public void Control_Trace_Of_A_Shorter_Chain_Can_Be_Read()
    {
        SpecificationTrace trace = AlternatingChain(1000).Trace(One);

        trace.GetFailureReasons().ShouldNotBeEmpty();
        trace.GetCauses().ShouldNotBeEmpty();
        trace.ToString().ShouldStartWith("[FAIL]");
        trace.ToMermaid().ShouldStartWith("flowchart TD");
    }

    [Fact]
    public void GetFailureReasons_Of_A_Deep_Trace_Should_Not_Overflow_The_Stack()
    {
        DeepTrace().GetFailureReasons().ShouldNotBeEmpty();
    }

    [Fact]
    public void GetCauses_Of_A_Deep_Trace_Should_Not_Overflow_The_Stack()
    {
        DeepTrace().GetCauses().ShouldNotBeEmpty();
    }

    [Fact]
    public void ToString_Of_A_Deep_Trace_Should_Not_Overflow_The_Stack()
    {
        DeepTrace().ToString().ShouldStartWith("[FAIL]");
    }

    [Fact]
    public void ToMermaid_Of_A_Deep_Trace_Should_Not_Overflow_The_Stack()
    {
        DeepTrace().ToMermaid().ShouldStartWith("flowchart TD");
    }

    // The guard clause traces a failed specification to list the reasons in its exception.
    [Fact]
    public void EnsureSatisfiedBy_Of_A_Deep_Chain_Should_Throw_Instead_Of_Overflowing_The_Stack()
    {
        ISpecification<Row> spec = AlternatingChain(Operands);

        Should.Throw<SpecificationNotSatisfiedException>(() => spec.EnsureSatisfiedBy(One));
    }
}
