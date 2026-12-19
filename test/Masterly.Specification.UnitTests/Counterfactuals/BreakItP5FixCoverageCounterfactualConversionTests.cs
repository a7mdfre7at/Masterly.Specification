using Shouldly;

namespace Masterly.Specification.UnitTests;

public class BreakItP5FixCoverageCounterfactualConversionTests
{
    private sealed class Item
    {
        public long Long { get; set; }
        public int? MaybeInt { get; set; }
        public int Small { get; set; }
    }

    [Fact]
    public void A_Null_Peer_Read_Through_A_Conversion_Should_Not_Stop_The_Search()
    {
        ISpecification<Item> rule = Spec.Where<Item>(i => i.Long > i.MaybeInt && i.Long != i.MaybeInt);

        CounterfactualResult result = rule.HowToSatisfy(new Item { Long = 5, MaybeInt = null });

        result.IsAchievable.ShouldBeTrue(result.ToString());
        result.Best!.Changes.Select(c => $"{c.Member}={c.To}").ShouldBe(["MaybeInt=4"]);
    }

    [Fact]
    public void A_Peer_Value_That_Overflows_The_Checked_Conversion_Should_Be_Skipped()
    {
        ISpecification<Item> rule = Spec.Where<Item>(i => checked((int)i.Long) < i.Small);

        CounterfactualResult result = rule.HowToSatisfy(new Item { Long = 5, Small = 3 }, o => o.Consider(i => i.Long, long.MaxValue));

        result.Alternatives.Select(a => string.Join(",", a.Changes.Select(c => $"{c.Member}={c.To}"))).ShouldContain("Small=6");
    }
}
