using Shouldly;

namespace Masterly.Specification.UnitTests;

/// <summary>
/// break-it pass 5, area composition-p4-fixes: a bonus that asks, at evaluation time, a specification composed
/// from the threshold. Kept in its own class because it ends the test process.
/// </summary>
public class BreakItP5ScorecardOverflowTests
{
    private sealed class Applicant
    {
        public int Experience { get; set; }
        public bool HasDegree { get; set; }
        public bool IsVip { get; set; }
    }

    // The pass 4 case, for reference: the bonus asks the threshold itself.
    [Fact]
    public void Control_A_Bonus_That_Asks_The_Threshold_When_Evaluated_Should_Score()
    {
        Scorecard<Applicant> scorecard = Scorecard.For<Applicant>()
            .Add(a => a.Experience >= 5, 10, "Experienced")
            .Add(a => a.HasDegree, 5, "Degree");
        ISpecification<Applicant> qualified = scorecard.AtLeast(15);

        scorecard.Add(a => qualified.IsSatisfiedBy(a), 5, "Bonus");

        scorecard.Score(new Applicant { Experience = 7, HasDegree = true, IsVip = true }).ShouldBe(20);
    }

    // The bonus is for qualified VIPs, asked the same way.
    [Fact]
    public void A_Bonus_That_Asks_The_Threshold_And_Vip_When_Evaluated_Should_Score()
    {
        Scorecard<Applicant> scorecard = Scorecard.For<Applicant>()
            .Add(a => a.Experience >= 5, 10, "Experienced")
            .Add(a => a.HasDegree, 5, "Degree");
        ISpecification<Applicant> qualifiedVip = scorecard.AtLeast(15).And(Spec.Where<Applicant>(a => a.IsVip));

        scorecard.Add(a => qualifiedVip.IsSatisfiedBy(a), 5, "Bonus");

        scorecard.Score(new Applicant { Experience = 7, HasDegree = true, IsVip = true }).ShouldBe(20);
    }
}
