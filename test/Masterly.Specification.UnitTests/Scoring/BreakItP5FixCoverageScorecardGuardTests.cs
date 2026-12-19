using Shouldly;

namespace Masterly.Specification.UnitTests;

public class BreakItP5FixCoverageScorecardGuardTests
{
    [Fact]
    public void Threshold_Over_A_Value_Type_Should_Cut_Only_The_Same_Value()
    {
        Scorecard<int> scorecard = Scorecard.For<int>().Add(n => n > 0, 10, "Positive");
        ISpecification<int> qualified = scorecard.AtLeast(10);
        scorecard.Add(n => qualified.IsSatisfiedBy(n), 1, "Qualified itself");
        scorecard.Add(n => n > 1 && qualified.IsSatisfiedBy(n - 1), 5, "Predecessor qualified");

        qualified.IsSatisfiedBy(1).ShouldBeTrue();
        scorecard.Score(1).ShouldBe(11);
        scorecard.Score(2).ShouldBe(16);
        scorecard.Score(0).ShouldBe(0);
    }
}
