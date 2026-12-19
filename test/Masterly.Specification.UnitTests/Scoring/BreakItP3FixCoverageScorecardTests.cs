using Shouldly;

namespace Masterly.Specification.UnitTests;

public class BreakItP3FixCoverageScorecardTests
{
    private sealed class Applicant
    {
        public int Experience { get; set; }
        public bool HasDegree { get; set; }
    }

    [Fact]
    public void Two_Scorecards_Rewarding_Each_Others_Threshold_Should_Score()
    {
        Scorecard<Applicant> experience = Scorecard.For<Applicant>().Add(a => a.Experience >= 5, 10, "Experienced");
        Scorecard<Applicant> education = Scorecard.For<Applicant>().Add(a => a.HasDegree, 5, "Degree");
        experience.Add(education.AtLeast(5), 1, "Educated");
        education.Add(experience.AtLeast(10), 1, "Experienced enough");

        Applicant applicant = new() { Experience = 7, HasDegree = true };

        experience.Score(applicant).ShouldBe(11);
        education.Score(applicant).ShouldBe(6);
        new[] { applicant }.AsQueryable().Select(experience.ToExpression()).ShouldBe([11d]);
    }
}
