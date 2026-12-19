using Shouldly;

namespace Masterly.Specification.UnitTests;

/// <summary>
/// Runs the tree features on a thread with a small stack, so that every recursive step of the tree builder
/// and of its consumers reaches the point where it moves to a larger stack.
/// </summary>
public class BreakItP4FixCoverageDeepTreeTests
{
    private const int Operands = 2000;
    private const int SmallStack = 256 * 1024;

    private sealed class Row
    {
        public int Id { get; set; }
    }

    private static readonly Row One = new() { Id = 1 };

    private static ISpecification<Row> AlternatingChain()
    {
        ISpecification<Row> a = Spec.Where<Row>(r => r.Id != -1);
        ISpecification<Row> b = Spec.Where<Row>(r => r.Id != -2);
        ISpecification<Row> spec = a;
        for (var i = 1; i < Operands; i++)
            spec = i % 2 == 0 ? spec.And(a) : spec.Or(b);

        return spec;
    }

    private static TResult OnSmallStack<TResult>(Func<TResult> action)
    {
        TResult result = default!;
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                result = action();
            }
            catch (Exception exception)
            {
                failure = exception;
            }
        }, SmallStack);

        thread.Start();
        thread.Join();
        failure.ShouldBeNull();
        return result;
    }

    [Fact]
    public void Trace_Should_Evaluate_A_Deep_Tree_On_A_Small_Stack()
    {
        OnSmallStack(() => AlternatingChain().Trace(One).IsSatisfied).ShouldBeTrue();
    }

    [Fact]
    public void Describe_Should_Describe_A_Deep_Tree_On_A_Small_Stack()
    {
        OnSmallStack(() => AlternatingChain().Describe()).ShouldContain(" OR ");
    }

    [Fact]
    public void ToTreeString_Should_Render_A_Deep_Tree_On_A_Small_Stack()
    {
        OnSmallStack(() => AlternatingChain().ToTreeString()).ShouldStartWith("OR");
    }

    [Fact]
    public void ToMermaid_Should_Number_Every_Node_Of_A_Deep_Tree_On_A_Small_Stack()
    {
        var mermaid = OnSmallStack(() => AlternatingChain().ToMermaid());

        // Two children under every one of the 1999 junctions: 3999 nodes, numbered without gaps.
        mermaid.ShouldContain("n3998[");
        mermaid.ShouldNotContain("n3999");
    }

    [Fact]
    public void Analyze_Should_Analyze_A_Deep_Tree_On_A_Small_Stack()
    {
        OnSmallStack(() => AlternatingChain().Analyze().Conditions.Count).ShouldBe(2);
    }
}
