using Shouldly;

namespace Masterly.Specification.UnitTests;

public class BreakItP5FixCoverageScorecardTierTests
{
    private sealed class Applicant
    {
        public int Experience { get; set; }
        public bool HasDegree { get; set; }
        public bool IsLate { get; set; }
    }

    [Fact]
    public void Threshold_Should_Count_A_Penalty_After_It_Is_Reached()
    {
        Scorecard<Applicant> scorecard = Scorecard.For<Applicant>()
            .Add(a => a.Experience >= 5, 10, "Experienced")
            .Add(a => a.IsLate, -5, "Late")
            .Add(a => a.HasDegree, 5, "Degree");
        ISpecification<Applicant> qualified = scorecard.AtLeast(10);
        Applicant applicant = new() { Experience = 7, IsLate = true };

        qualified.IsSatisfiedBy(applicant).ShouldBeFalse();
        new[] { applicant }.AsQueryable().Any(qualified.ToExpression()).ShouldBeFalse();
    }
}
