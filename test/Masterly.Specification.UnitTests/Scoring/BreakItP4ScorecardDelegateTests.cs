using Shouldly;

namespace Masterly.Specification.UnitTests;

/// <summary>
/// break-it pass 4, area composition-p3-fixes: a bonus for reaching the scorecard's own threshold, where the
/// criterion asks the threshold at evaluation time. Kept in its own class because it ends the test process.
/// </summary>
public class BreakItP4ScorecardDelegateTests
{
    private sealed class Applicant
    {
        public int Experience { get; set; }
        public bool HasDegree { get; set; }
    }

    [Fact]
    public void A_Bonus_That_Asks_The_Threshold_When_Evaluated_Should_Score()
    {
        Scorecard<Applicant> scorecard = Scorecard.For<Applicant>()
            .Add(a => a.Experience >= 5, 10, "Experienced")
            .Add(a => a.HasDegree, 5, "Degree");
        ISpecification<Applicant> qualified = scorecard.AtLeast(15);

        scorecard.Add(a => qualified.IsSatisfiedBy(a), 5, "Bonus");

        scorecard.Score(new Applicant { Experience = 7, HasDegree = true }).ShouldBe(20);
    }
}
