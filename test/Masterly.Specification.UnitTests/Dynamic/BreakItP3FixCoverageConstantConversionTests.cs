using Shouldly;

namespace Masterly.Specification.UnitTests;

public class BreakItP3FixCoverageConstantConversionTests
{
    private sealed class Item
    {
        public decimal Price { get; set; }
    }

    [Fact]
    public void Captured_Double_Cast_To_Decimal_Should_Become_The_Rule_Value()
    {
        double limit = 2.5;

        FilterRule rule = Spec.Where<Item>(i => i.Price > (decimal)limit).ToFilterRule();

        rule.Operator.ShouldBe("gt");
        rule.Value.ShouldBe(2.5m);
    }

    [Fact]
    public void Captured_Double_That_Cannot_Become_A_Decimal_Should_Be_Refused()
    {
        double limit = double.NaN;

        Spec.Where<Item>(i => i.Price > (decimal)limit).TryToFilterRule(out _).ShouldBeFalse();
    }
}
