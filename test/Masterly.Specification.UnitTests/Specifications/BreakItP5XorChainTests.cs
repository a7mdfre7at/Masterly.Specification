using Shouldly;

namespace Masterly.Specification.UnitTests;

/// <summary>break-it pass 5, area logic-p4-fixes: BI-5.15, a Xor chain costs exponential time.</summary>
public class BreakItP5XorChainTests
{
    [Fact]
    public void Xor_Chain_Of_30_Should_Evaluate_Within_Seconds()
    {
        ISpecification<int> chain = new ExpressionSpecification<int>(x => x > 0);
        for (int i = 1; i < 30; i++)
        {
            int bound = i;
            chain = chain.Xor(new ExpressionSpecification<int>(x => x > bound));
        }

        // 15 of the 30 operands hold for 15, an odd count; 16 of them hold for 16, an even count.
        Task<(bool, bool)> evaluation = Task.Run(() => (chain.IsSatisfiedBy(15), chain.IsSatisfiedBy(16)));

        evaluation.Wait(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken).ShouldBeTrue();
        evaluation.Result.ShouldBe((true, false));
    }
}
