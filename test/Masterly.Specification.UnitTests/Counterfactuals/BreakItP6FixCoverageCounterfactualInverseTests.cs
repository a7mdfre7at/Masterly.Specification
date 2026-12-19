using System.Numerics;
using Shouldly;

namespace Masterly.Specification.UnitTests;

// Covers the inverse conversions that give the narrower side of a mixed-type comparison its candidates (BI-6.27).
public class BreakItP6FixCoverageCounterfactualInverseTests
{
    private sealed class Wide
    {
        public int Small { get; set; }
        public long Long { get; set; }
    }

    [Fact]
    public void An_Int128_Value_That_Does_Not_Fit_The_Member_Should_Offer_No_Candidate()
    {
        Int128 limit = Int128.MaxValue;
        ISpecification<Wide> rule = Spec.Where<Wide>(w => w.Small < limit);

        CounterfactualResult result = rule.HowToViolate(new Wide { Small = 3 });

        result.IsAchievable.ShouldBeFalse();
    }

    [Fact]
    public void A_BigInteger_Value_Whose_Conversion_Overflows_Should_Offer_No_Candidate()
    {
        BigInteger limit = BigInteger.Pow(2, 70);
        ISpecification<Wide> rule = Spec.Where<Wide>(w => w.Long < limit);

        CounterfactualResult result = rule.HowToViolate(new Wide { Long = 3 });

        result.IsAchievable.ShouldBeFalse();
    }
}
