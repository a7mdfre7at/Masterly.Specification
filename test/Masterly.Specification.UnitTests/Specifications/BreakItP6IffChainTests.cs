using Shouldly;

namespace Masterly.Specification.UnitTests;

/// <summary>
/// break-it pass 6, area logic-p5-fixes: BI-5.15 was fixed in XorSpecification only. IffSpecification builds
/// (A &amp;&amp; B) || (!A &amp;&amp; !B), which repeats both operands in the same way, so an Iff chain still doubles
/// its expression per term. The test is BreakItP5XorChainTests with Iff instead of Xor, and 22 terms instead
/// of 30 so that the evaluation it leaves behind ends within a minute.
/// </summary>
public class BreakItP6IffChainTests
{
    private static ISpecification<int> IffChain(int terms)
    {
        ISpecification<int> chain = new ExpressionSpecification<int>(x => x > 0);
        for (int i = 1; i < terms; i++)
        {
            int bound = i;
            chain = chain.Iff(new ExpressionSpecification<int>(x => x > bound));
        }

        return chain;
    }

    // Control: a short chain. Iff over n operands holds when an even number of them fail.
    [Fact]
    public void Control_Iff_Chain_Of_8_Evaluates()
    {
        ISpecification<int> chain = IffChain(8);

        // For 4, operands x > 4 .. x > 7 fail (4 of them); for 5, three fail.
        chain.IsSatisfiedBy(4).ShouldBeTrue();
        chain.IsSatisfiedBy(5).ShouldBeFalse();
    }

    [Fact]
    public void Iff_Chain_Of_22_Should_Evaluate_Within_Seconds()
    {
        ISpecification<int> chain = IffChain(22);

        // For 10, operands x > 10 .. x > 21 fail (12 of them); for 11, eleven fail.
        Task<(bool, bool)> evaluation = Task.Run(() => (chain.IsSatisfiedBy(10), chain.IsSatisfiedBy(11)));

        evaluation.Wait(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken).ShouldBeTrue();
        evaluation.Result.ShouldBe((true, false));
    }
}
