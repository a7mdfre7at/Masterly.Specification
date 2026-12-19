using Shouldly;

namespace Masterly.Specification.UnitTests;

public class BreakItP3FixCoverageObjectEqualityTests
{
    private sealed class Holder
    {
        public object? Payload { get; init; }
    }

    [Fact]
    public void Equality_On_An_Object_Member_Holding_A_Double_Should_Compare_By_Value()
    {
        ISpecification<Holder> spec = Spec.Parse<Holder>("Payload == 0.5");

        spec.IsSatisfiedBy(new Holder { Payload = 0.5 }).ShouldBeTrue();
        spec.IsSatisfiedBy(new Holder { Payload = 0.25f }).ShouldBeFalse();
        spec.IsSatisfiedBy(new Holder { Payload = "0.5" }).ShouldBeFalse();
    }
}
