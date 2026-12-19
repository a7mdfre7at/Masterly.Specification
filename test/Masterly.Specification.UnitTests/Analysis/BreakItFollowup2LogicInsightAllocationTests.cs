using Shouldly;

namespace Masterly.Specification.UnitTests;

/// <summary>
/// break-it follow-up FL9: ToTreeString kept a prefix string for every line of a deep tree, and Describe concatenated
/// the text one parenthesised level at a time. Allocations are counted on a thread with a large stack, so that no part
/// of the old recursive walks continued on StackGuard's thread, where they would not be counted.
/// </summary>
public class BreakItFollowup2LogicInsightAllocationTests
{
    private sealed class Row
    {
        public int Id { get; set; }
    }

    // ((a OR b) AND c) OR d ...: a tree as deep as it is long.
    private static ISpecification<Row> AlternatingChain(int operands)
    {
        ISpecification<Row> leaf = Spec.Where<Row>(r => r.Id == 1);
        ISpecification<Row> spec = leaf;
        for (int i = 1; i < operands; i++)
            spec = i % 2 == 0 ? spec.And(leaf) : spec.Or(leaf);

        return spec;
    }

    // What writing the text allocates beyond building the tree, which both features do first.
    private static (string Text, long Allocated) Measure(ISpecification<Row> spec, Func<ISpecification<Row>, string> write)
    {
        string text = string.Empty;
        long allocated = 0;

        Thread thread = new(() =>
        {
            spec.ToTree();
            write(spec);

            long before = GC.GetAllocatedBytesForCurrentThread();
            spec.ToTree();
            long tree = GC.GetAllocatedBytesForCurrentThread() - before;

            before = GC.GetAllocatedBytesForCurrentThread();
            text = write(spec);
            allocated = GC.GetAllocatedBytesForCurrentThread() - before - tree;
        }, 256 * 1024 * 1024);
        thread.Start();
        thread.Join();

        return (text, allocated);
    }

    // Control: the texts the fix must keep.
    [Fact]
    public void Control_The_Texts_Of_A_Short_Alternating_Chain()
    {
        ISpecification<Row> spec = AlternatingChain(4);

        spec.Describe().ShouldBe("((Id == 1 OR Id == 1) AND Id == 1) OR Id == 1");
        spec.ToTreeString().ShouldBe(string.Join(Environment.NewLine,
            "OR",
            "|-- AND",
            "|   |-- OR",
            "|   |   |-- Id == 1",
            "|   |   `-- Id == 1",
            "|   `-- Id == 1",
            "`-- Id == 1"));
    }

    // The text itself grows with the square of the depth; writing it should cost about twice its size (the builder and
    // the string), not the indentation of every line kept again as separate strings.
    [Fact]
    public void ToTreeString_Of_A_Deep_Tree_Should_Not_Allocate_Indentation_Strings()
    {
        (string text, long allocated) = Measure(AlternatingChain(2000), static s => s.ToTreeString());

        text.ShouldEndWith("`-- Id == 1");
        allocated.ShouldBeLessThan(3L * 2 * text.Length);
    }

    // The text grows with the depth; writing it should too, not with its square.
    [Fact]
    public void Describe_Of_A_Deep_Tree_Should_Allocate_Linearly()
    {
        (string text, long allocated) = Measure(AlternatingChain(2000), static s => s.Describe());

        text.ShouldEndWith(" OR Id == 1");
        allocated.ShouldBeLessThan(16L * 2 * text.Length);
    }
}
