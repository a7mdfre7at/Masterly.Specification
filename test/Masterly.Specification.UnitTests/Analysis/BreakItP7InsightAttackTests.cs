using System.Runtime.ExceptionServices;
using Shouldly;

namespace Masterly.Specification.UnitTests;

/// <summary>
/// Break-it pass 7, area delete-and-analysis (b): Describe, ToTreeString, ToMermaid and Trace on deep shapes. Each
/// test marked CRASH kills the test host with a stack overflow, so it is run alone:
/// dotnet test test/Masterly.Specification.UnitTests -f net11.0 --filter "FullyQualifiedName~BreakItP7InsightAttackTests.NAME"
/// </summary>
public class BreakItP7InsightAttackTests
{
    private const int OneMegabyte = 1024 * 1024;

    private sealed class Row
    {
        public int Id { get; set; }

        public bool Active { get; set; }
    }

    private static TResult OnAThreadOf<TResult>(int stackSize, Func<TResult> action)
    {
        TResult result = default!;
        ExceptionDispatchInfo? failure = null;
        Thread thread = new(() =>
        {
            try
            {
                result = action();
            }
            catch (Exception exception)
            {
                failure = ExceptionDispatchInfo.Capture(exception);
            }
        }, stackSize);
        thread.Start();
        thread.Join();
        failure?.Throw();
        return result;
    }

    // An else-if ladder: When(c1, s1).Otherwise(When(c2, s2).Otherwise(...)).
    private static ISpecification<Row> ElseIfLadder(int rungs)
    {
        ISpecification<Row> spec = Spec.Where<Row>(r => r.Id > 0);
        for (int i = 1; i < rungs; i++)
        {
            int id = i;
            spec = PipelineExtensions.When<Row>(r => r.Id == id, Spec.Where<Row>(r => r.Active)).Otherwise(spec);
        }

        return spec;
    }

    // Control: the ladder itself is evaluated at this depth.
    [Fact]
    public void Control_An_Else_If_Ladder_Of_4000_Rungs_Is_Evaluated()
    {
        ISpecification<Row> spec = ElseIfLadder(4000);

        OnAThreadOf(OneMegabyte, () => spec.IsSatisfiedBy(new Row { Id = 7, Active = true })).ShouldBeTrue();
    }

    // Control: a short ladder is described.
    [Fact]
    public void Control_A_Short_Else_If_Ladder_Is_Described()
    {
        ElseIfLadder(3).Describe().ShouldNotBeEmpty();
        ElseIfLadder(3).Trace(new Row { Id = 7, Active = true }).IsSatisfied.ShouldBeTrue();
    }

    // CRASH. The tree is built from the ladder's expression, which ConditionalSpecification builds by unguarded recursion.
    [Fact]
    public void Describe_Of_An_Else_If_Ladder_Of_4000_Rungs_Should_Not_Overflow_The_Stack()
    {
        ISpecification<Row> spec = ElseIfLadder(4000);

        OnAThreadOf(OneMegabyte, () => spec.Describe()).ShouldNotBeEmpty();
    }

    // CRASH.
    [Fact]
    public void ToTreeString_Of_An_Else_If_Ladder_Of_4000_Rungs_Should_Not_Overflow_The_Stack()
    {
        ISpecification<Row> spec = ElseIfLadder(4000);

        OnAThreadOf(OneMegabyte, () => spec.ToTreeString()).ShouldNotBeEmpty();
    }

    // CRASH.
    [Fact]
    public void ToMermaid_Of_An_Else_If_Ladder_Of_4000_Rungs_Should_Not_Overflow_The_Stack()
    {
        ISpecification<Row> spec = ElseIfLadder(4000);

        OnAThreadOf(OneMegabyte, () => spec.ToMermaid()).ShouldStartWith("flowchart TD");
    }

    // CRASH.
    [Fact]
    public void Trace_Of_An_Else_If_Ladder_Of_4000_Rungs_Should_Not_Overflow_The_Stack()
    {
        ISpecification<Row> spec = ElseIfLadder(4000);

        OnAThreadOf(OneMegabyte, () => spec.Trace(new Row { Id = 7, Active = true }).IsSatisfied).ShouldBeTrue();
    }

    // CRASH.
    [Fact]
    public void Explain_Of_An_Else_If_Ladder_Of_4000_Rungs_Should_Not_Overflow_The_Stack()
    {
        ISpecification<Row> spec = ElseIfLadder(4000);

        OnAThreadOf(OneMegabyte, () => spec.Explain()).ShouldNotBeEmpty();
    }

    // a.And(b.And(c.And(...))) and ((a.And(b)).And(c))...: the same operands, nested on the right or on the left.
    private static ISpecification<Row> AndChain(int operands, bool rightNested)
    {
        ISpecification<Row> spec = Spec.Where<Row>(r => r.Id > 0);
        for (int i = 1; i < operands; i++)
        {
            ISpecification<Row> operand = Spec.Where<Row>(r => r.Id > 0);
            spec = rightNested ? operand.And(spec) : spec.And(operand);
        }

        return spec;
    }

    // Allocations are counted on a thread with a large stack, so that none of the work moves to StackGuard's thread,
    // where it would not be counted.
    private static (string Text, long Allocated) Measure(Func<string> write)
    {
        return OnAThreadOf(256 * 1024 * 1024, () =>
        {
            write();

            long before = GC.GetAllocatedBytesForCurrentThread();
            string text = write();
            return (text, GC.GetAllocatedBytesForCurrentThread() - before);
        });
    }

    // Control: nested on the left, the three texts cost memory in proportion to their size.
    [Fact]
    public void Control_The_Texts_Of_A_Left_Nested_And_Chain_Allocate_In_Proportion_To_Their_Size()
    {
        ISpecification<Row> spec = AndChain(20_000, rightNested: false);

        foreach (Func<string> write in new Func<string>[] { () => spec.Describe(), () => spec.ToTreeString(), () => spec.ToMermaid() })
        {
            (string text, long allocated) = Measure(write);
            allocated.ShouldBeLessThan(100L * 2 * text.Length);
        }
    }

    // The same operands nested on the right give the same text (one AND of 20,000 conditions) ...
    [Fact]
    public void Control_A_Right_Nested_And_Chain_Has_The_Text_Of_The_Left_Nested_One()
    {
        AndChain(2000, rightNested: true).Describe().ShouldBe(AndChain(2000, rightNested: false).Describe());
        AndChain(2000, rightNested: true).ToTreeString().ShouldBe(AndChain(2000, rightNested: false).ToTreeString());
    }
}
