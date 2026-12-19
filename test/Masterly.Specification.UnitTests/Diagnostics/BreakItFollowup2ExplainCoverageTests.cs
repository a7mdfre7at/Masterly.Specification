using Shouldly;

namespace Masterly.Specification.UnitTests;

/// <summary>
/// FL10: Explain writes into one builder, also when the walk of a deep tree moves to StackGuard's large stack.
/// </summary>
public class BreakItFollowup2ExplainCoverageTests
{
    private sealed class Row
    {
        public int Id { get; set; }
    }

    private static string ExplainOnAThreadOf(int stackSize, ISpecification<Row> specification)
    {
        string text = string.Empty;
        Thread thread = new(() => text = specification.Explain(), stackSize);
        thread.Start();
        thread.Join();
        return text;
    }

    [Fact]
    public void Explain_Of_A_Deep_Alternating_Tree_Should_Write_The_Same_Text_On_A_Small_Stack()
    {
        ISpecification<Row> leaf = Spec.Where<Row>(r => r.Id == 1);
        ISpecification<Row> chain = leaf;
        for (int i = 1; i < 5_000; i++)
            chain = i % 2 == 0 ? chain.And(leaf) : chain.Or(leaf);

        ISpecification<Row> specification = Spec.Where(chain.ToExpression());

        string onASmallStack = ExplainOnAThreadOf(512 * 1024, specification);

        onASmallStack.ShouldEndWith("OR (Id == 1)");
        (onASmallStack == ExplainOnAThreadOf(256 * 1024 * 1024, specification)).ShouldBeTrue();
    }
}
