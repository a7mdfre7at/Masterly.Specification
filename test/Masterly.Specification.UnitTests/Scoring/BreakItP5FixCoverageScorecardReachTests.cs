using Shouldly;

namespace Masterly.Specification.UnitTests;

/// <summary>Coverage for the structural exclusion of a criterion that reaches a scorecard threshold (BI-5.18).</summary>
public class BreakItP5FixCoverageScorecardReachTests
{
    private sealed class Applicant
    {
        public int Experience { get; set; }
        public bool HasDegree { get; set; }
    }

    [Fact]
    public void Threshold_Should_Agree_With_Its_Expression_When_A_Criterion_Asks_It_While_It_Is_Built()
    {
        Scorecard<Applicant> scorecard = Scorecard.For<Applicant>()
            .Add(a => a.Experience >= 5, 10, "Experienced");
        ISpecification<Applicant> qualified = scorecard.AtLeast(5);
        Applicant senior = new() { Experience = 7 };
        // The condition asks the threshold about another applicant whenever the criterion's expression is built.
        scorecard.Add(Spec.Where<Applicant>(a => a.HasDegree).OnlyWhen(() => qualified.IsSatisfiedBy(senior)), 5, "Degree");
        scorecard.Add(qualified, 100, "Self");

        Applicant graduate = new() { Experience = 1, HasDegree = true };
        Applicant junior = new() { Experience = 1 };
        Applicant[] applicants = [graduate, junior];

        applicants.AsQueryable().Where(qualified.ToExpression()).ShouldBe([graduate]);
        applicants.Where(qualified.IsSatisfiedBy).ShouldBe([graduate]);
    }
}
