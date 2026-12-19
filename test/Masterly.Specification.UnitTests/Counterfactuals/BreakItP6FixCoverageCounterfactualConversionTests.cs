using Shouldly;

namespace Masterly.Specification.UnitTests;

public class BreakItP6FixCoverageCounterfactualConversionTests
{
    // A conversion that gives null for "-": the peer's own value is offered instead.
    private sealed class Code
    {
        public static implicit operator Code?(string text) => text == "-" ? null : new Code();
    }

    private sealed class Pair
    {
        public string First { get; set; } = "";
        public string Second { get; set; } = "";
    }

    [Fact]
    public void HowToSatisfy_Should_Offer_The_Peer_Value_When_Its_Conversion_Gives_Null()
    {
        CounterfactualResult result = Spec.Where<Pair>(p => (Code?)p.First == (Code?)p.Second)
            .HowToSatisfy(new Pair { First = "x", Second = "-" }, o => o.Freeze(p => p.Second));

        result.Best!.ToString().ShouldBe("First: \"x\" -> \"-\"");
    }
}
