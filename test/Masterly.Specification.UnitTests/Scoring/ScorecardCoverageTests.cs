using Shouldly;

namespace Masterly.Specification.UnitTests;

public class ScorecardCoverageTests
{
    private sealed record Lead(string Name, bool HasEmail, int Visits);

    private static readonly Lead[] Leads = [new("A", true, 10), new("B", false, 1), new("C", true, 0)];

    [Fact]
    public void Criteria_Should_List_The_Criteria_In_Order_With_Resolved_Names()
    {
        Scorecard<Lead> scorecard = Scorecard.For<Lead>()
            .Add(l => l.HasEmail, 2d, "Email")
            .Add(Spec.Where<Lead>(l => l.Visits > 5).Named("Engaged"), 3d)
            .Add(l => l.Visits == 0, -1d);

        scorecard.Criteria.Select(c => c.Name).ShouldBe(["Email", "Engaged", "Visits == 0"]);
        scorecard.Criteria.Select(c => c.Weight).ShouldBe([2d, 3d, -1d]);
        scorecard.MaxScore.ShouldBe(5d);
    }

    [Fact]
    public void Empty_Scorecard_Should_Score_Zero_Through_Both_Paths()
    {
        Scorecard<Lead> scorecard = Scorecard.For<Lead>();

        scorecard.Criteria.ShouldBeEmpty();
        scorecard.ToExpression().ToString().ShouldBe("x => 0");
        Leads.AsQueryable().Select(scorecard.ToExpression()).ShouldBe([0d, 0d, 0d]);
        Leads.Select(scorecard.Score).ShouldBe([0d, 0d, 0d]);
        Leads.AsQueryable().Where(scorecard.AtLeast(0d).ToExpression()).Count().ShouldBe(3);
        Leads.AsQueryable().Where(scorecard.AtLeast(0.5d).ToExpression()).ShouldBeEmpty();
    }
}
