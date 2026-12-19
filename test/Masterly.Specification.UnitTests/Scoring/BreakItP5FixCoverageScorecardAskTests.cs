using Shouldly;

namespace Masterly.Specification.UnitTests;

/// <summary>
/// Covers the guard that evaluates, inside a threshold's expression, a criterion that asks a specification.
/// </summary>
public class BreakItP5FixCoverageScorecardAskTests
{
    private sealed class Applicant
    {
        public int Experience { get; set; }
        public bool HasDegree { get; set; }
    }

    [Fact]
    public void Threshold_Expression_With_A_Bonus_That_Asks_The_Threshold_Should_Agree_With_IsSatisfiedBy()
    {
        Scorecard<Applicant> scorecard = Scorecard.For<Applicant>()
            .Add(a => a.Experience >= 5, 10, "Experienced")
            .Add(a => a.HasDegree, 5, "Degree");
        ISpecification<Applicant> threshold = scorecard.AtLeast(15);
        scorecard.Add(a => threshold.IsSatisfiedBy(a), 5, "Bonus");
        var applicant = new Applicant { Experience = 7, HasDegree = true };

        var matched = new[] { applicant }.AsQueryable().Where(threshold.ToExpression()).ToList();

        matched.ShouldBe([applicant]);
        threshold.IsSatisfiedBy(applicant).ShouldBeTrue();
    }
}
