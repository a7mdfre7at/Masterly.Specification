using Shouldly;

namespace Masterly.Specification.UnitTests;

/// <summary>
/// break-it follow-up FL10: Explain writes a chain of one operator in one pass (FL3), but each level of a tree that
/// alternates &amp;&amp; and || returned its text as a string that the level above copied, so the cost grew with the
/// square of the depth. Allocations are counted on a thread with a large stack, so that no part of the old recursive
/// walk continued on StackGuard's thread, where it would not be counted.
/// </summary>
public class BreakItFollowup2LogicExplainAllocationTests
{
    private sealed class Row
    {
        public int Id { get; set; }
    }

    // ((a OR b) AND c) OR d ..., held as a plain expression so that Explain only writes text.
    private static ISpecification<Row> AlternatingChain(int operands)
    {
        ISpecification<Row> leaf = Spec.Where<Row>(r => r.Id == 1);
        ISpecification<Row> spec = leaf;
        for (int i = 1; i < operands; i++)
            spec = i % 2 == 0 ? spec.And(leaf) : spec.Or(leaf);

        return Spec.Where(spec.ToExpression());
    }

    // Control: the text the fix must keep.
    [Fact]
    public void Control_The_Explanation_Of_A_Short_Alternating_Chain()
    {
        AlternatingChain(4).Explain().ShouldBe("(((Id == 1) OR (Id == 1)) AND (Id == 1)) OR (Id == 1)");
    }

    // The text grows with the depth; writing it should too, not with its square.
    [Fact]
    public void Explain_Of_A_Deep_Alternating_Tree_Should_Allocate_Linearly()
    {
        ISpecification<Row> spec = AlternatingChain(2000);
        string text = string.Empty;
        long allocated = 0;

        Thread thread = new(() =>
        {
            spec.Explain();

            long before = GC.GetAllocatedBytesForCurrentThread();
            text = spec.Explain();
            allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        }, 256 * 1024 * 1024);
        thread.Start();
        thread.Join();

        text.ShouldEndWith(") OR (Id == 1)");
        allocated.ShouldBeLessThan(16L * 2 * text.Length);
    }
}
