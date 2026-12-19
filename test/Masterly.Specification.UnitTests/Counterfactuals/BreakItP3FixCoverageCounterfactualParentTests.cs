using Shouldly;

namespace Masterly.Specification.UnitTests;

public class BreakItP3FixCoverageCounterfactualParentTests
{
    private sealed class Tier
    {
        public decimal MinSpend { get; set; }
    }

    private sealed class Customer
    {
        public Tier Tier { get; set; } = new();
        public decimal Spend { get; set; }
    }

    [Fact]
    public void Values_Considered_For_A_Frozen_Parent_Should_Not_Change_The_Answer_For_Its_Childrens_Peers()
    {
        Tier silver = new() { MinSpend = 100m };
        Tier gold = new() { MinSpend = 1000m };
        ISpecification<Customer> upgraded = Spec.Where<Customer>(c => c.Tier != gold && c.Tier.MinSpend <= c.Spend);
        Customer customer = new() { Tier = silver, Spend = 50m };

        CounterfactualResult considered = upgraded.HowToSatisfy(
            customer, o => o.Consider(c => c.Tier, gold).Freeze(c => c.Tier).Freeze(c => c.Tier.MinSpend));
        CounterfactualResult plain = upgraded.HowToSatisfy(
            customer, o => o.Freeze(c => c.Tier).Freeze(c => c.Tier.MinSpend));

        considered.ToString().ShouldBe(plain.ToString());
        string.Join(" | ", considered.Alternatives).ShouldBe("Spend: 50 -> 100");
    }
}
