using Shouldly;

namespace Masterly.Specification.UnitTests;

public class BreakItP3FixCoverageCounterfactualWideTests
{
    private sealed class Wide
    {
        public UInt128 Count { get; set; }
        public Half Small { get; set; }
        public float Weight { get; set; }
    }

    [Fact]
    public void UInt128_Member_Should_Be_Stepped_Both_Ways_Past_A_Bound()
    {
        UInt128 five = 5;

        Spec.Where<Wide>(w => w.Count > five).HowToSatisfy(new Wide()).Best!.Changes[0].To.ShouldBe((UInt128)6);
        Spec.Where<Wide>(w => w.Count < five).HowToSatisfy(new Wide { Count = 9 }).Best!.Changes[0].To.ShouldBe((UInt128)4);
    }

    [Fact]
    public void Half_Member_Should_Be_Stepped_To_The_Adjacent_Value_Both_Ways()
    {
        Half one = (Half)1;

        Spec.Where<Wide>(w => w.Small > one).HowToSatisfy(new Wide()).Best!.Changes[0].To.ShouldBe(Half.BitIncrement(one));
        Spec.Where<Wide>(w => w.Small < one).HowToSatisfy(new Wide { Small = (Half)3 }).Best!.Changes[0].To.ShouldBe(Half.BitDecrement(one));
    }

    [Fact]
    public void Float_Member_Should_Be_Offered_The_Float_Just_Past_A_Double_Bound()
    {
        // (float)0.1 is above 0.1, so "under 0.1" is first met by the float just below it.
        Spec.Where<Wide>(w => w.Weight < 0.1 && w.Weight > 0.0999999).HowToSatisfy(new Wide { Weight = 5f })
            .Best!.Changes[0].To.ShouldBe(MathF.BitDecrement(0.1f));
    }
}
