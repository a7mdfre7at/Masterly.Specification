using Shouldly;

namespace Masterly.Specification.UnitTests;

/// <summary>
/// break-it pass 6, area logic-p5-fixes: pass 5 guarded GetCauses, GetFailureReasons, ToString and ToMermaid,
/// and its control test calls HasErrors and DescendantsAndSelf "the members that do not recurse on the call
/// stack". They do: DescendantsAndSelf is an iterator that enumerates each child's DescendantsAndSelf, so one
/// MoveNext is nested per level of the tree, with no stack guard. SpecificationNode.DescendantsAndSelf and
/// Leaves are written the same way. The overflow kills the test host. Run one test at a time.
/// </summary>
public class BreakItP6TraceIteratorTests
{
    // The depth BreakItP5TraceResultTests uses.
    private const int Operands = 5000;

    private sealed class Row
    {
        public int Id { get; set; }
    }

    private static readonly Row One = new() { Id = 1 };

    private static ISpecification<Row> FailingLeaf(int i)
    {
        int id = -i - 1;
        return Spec.Where<Row>(r => r.Id == id);
    }

    // What the fluent builder produces: ((a OR b) AND c) OR d ... (BreakItP5TraceResultTests.AlternatingChain)
    private static ISpecification<Row> AlternatingChain(int operands)
    {
        ISpecification<Row> spec = FailingLeaf(0);
        for (int i = 1; i < operands; i++)
            spec = i % 2 == 0 ? spec.And(FailingLeaf(i)) : spec.Or(FailingLeaf(i));

        return spec;
    }

    // A thread with the 512 KB stack that 64-bit IIS gives its threads.
    private static TResult OnA512KbThread<TResult>(Func<TResult> call)
    {
        TResult result = default!;
        Thread thread = new(() => result = call(), 512 * 1024);
        thread.Start();
        thread.Join();
        return result;
    }

    // Control: on that thread the trace is produced and the guarded readers work (what pass 5 fixed).
    [Fact]
    public void Control_The_Guarded_Readers_Work_On_A_512KB_Thread()
    {
        ISpecification<Row> spec = AlternatingChain(Operands);

        OnA512KbThread(() => spec.Trace(One).GetCauses().Count).ShouldBe(Operands);
        OnA512KbThread(() => spec.Trace(One).GetFailureReasons().Count).ShouldBe(Operands);
    }

    [Fact]
    public void HasErrors_Of_A_Deep_Trace_On_A_512KB_Thread_Should_Not_Overflow_The_Stack()
    {
        ISpecification<Row> spec = AlternatingChain(Operands);

        OnA512KbThread(() => spec.Trace(One).HasErrors).ShouldBeFalse();
    }

    [Fact]
    public void DescendantsAndSelf_Of_A_Deep_Trace_On_A_512KB_Thread_Should_Not_Overflow_The_Stack()
    {
        ISpecification<Row> spec = AlternatingChain(Operands);

        OnA512KbThread(() => spec.Trace(One).DescendantsAndSelf().Count(static t => t.Node.IsLeaf)).ShouldBe(Operands);
    }

    [Fact]
    public void Leaves_Of_A_Deep_Tree_On_A_512KB_Thread_Should_Not_Overflow_The_Stack()
    {
        ISpecification<Row> spec = AlternatingChain(Operands);

        OnA512KbThread(() => spec.ToTree().Leaves().Count()).ShouldBe(Operands);
    }

    // On a thread of the default size the limit is higher.
    [Fact]
    public void HasErrors_Of_A_Trace_40000_Levels_Deep_Should_Not_Overflow_The_Stack()
    {
        AlternatingChain(40000).Trace(One).HasErrors.ShouldBeFalse();
    }
}
