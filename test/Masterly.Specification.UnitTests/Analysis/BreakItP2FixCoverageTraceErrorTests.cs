using Shouldly;

namespace Masterly.Specification.UnitTests;

public class BreakItP2FixCoverageTraceErrorTests
{
    private sealed class Customer
    {
        public int Age { get; init; }
        public bool IsPremium { get; init; }

        public int Broken => throw new InvalidOperationException("broken getter");
    }

    private static readonly ISpecification<Customer> Broken = Spec.Where<Customer>(c => c.Broken > 0);
    private static readonly ISpecification<Customer> Adult = Spec.Where<Customer>(c => c.Age >= 18);
    private static readonly ISpecification<Customer> Premium = Spec.Where<Customer>(c => c.IsPremium);

    private static readonly Customer AdultNotPremium = new() { Age = 30, IsPremium = false };

    [Fact]
    public void Nor_Should_Fail_With_The_Error_When_Its_Outcome_Depends_On_A_Throwing_Condition()
    {
        SpecificationTrace trace = Broken.Nor(Premium).Trace(AdultNotPremium);

        trace.IsSatisfied.ShouldBeFalse();
        trace.Error.ShouldBeOfType<InvalidOperationException>();
        trace.GetFailureReasons().ShouldBe(["Broken > 0 could not be evaluated: broken getter"]);
    }

    [Fact]
    public void Or_Should_Pass_Without_An_Error_When_Another_Child_Decides_It()
    {
        SpecificationTrace trace = Broken.Or(Adult).Trace(AdultNotPremium);

        trace.IsSatisfied.ShouldBeTrue();
        trace.Error.ShouldBeNull();
        trace.HasErrors.ShouldBeTrue();
    }

    [Fact]
    public void AtMost_With_Many_Children_Should_Fail_When_A_Throwing_Condition_Could_Exceed_The_Count()
    {
        SpecificationTrace trace = Specifications.AtMost(1, Broken, Adult, Premium, Premium).Trace(AdultNotPremium);

        trace.IsSatisfied.ShouldBeFalse();
        trace.Error.ShouldBeOfType<InvalidOperationException>();
    }

    [Fact]
    public void AtLeast_With_Many_Children_Should_Pass_When_The_Count_Is_Reached_Without_The_Throwing_Condition()
    {
        SpecificationTrace trace = Specifications.AtLeast(1, Broken, Adult, Premium, Premium).Trace(AdultNotPremium);

        trace.IsSatisfied.ShouldBeTrue();
        trace.Error.ShouldBeNull();
    }
}
