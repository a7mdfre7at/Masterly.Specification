using Shouldly;

namespace Masterly.Specification.UnitTests;

public class BreakItP2FixCoverageCounterfactualPeerTests
{
    private sealed class Item
    {
        public int A { get; set; }
        public int B { get; set; }
    }

    [Fact]
    public void A_Member_Compared_With_A_Peer_Should_Be_Offered_The_Values_Considered_For_The_Peer()
    {
        ISpecification<Item> rule = Spec.Where<Item>(i => i.A > i.B && i.B % 7 == 1 && i.B > 40);

        CounterfactualResult result = rule.HowToSatisfy(new Item { A = 5, B = 3 }, o => o.Consider(i => i.B, 50));

        result.IsAchievable.ShouldBeTrue(result.ToString());
        result.Best!.Changes.Select(c => $"{c.Member}={c.To}").ShouldBe(["A=51", "B=50"], ignoreOrder: true);
    }
}
