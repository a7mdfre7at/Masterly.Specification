using System.Linq.Expressions;
using Shouldly;

namespace Masterly.Specification.UnitTests;

public class ScorecardTests
{
    private record Candidate(string Name, int YearsOfExperience, bool KnowsCSharp, bool KnowsSql, bool IsRemote, bool HasGapInHistory);

    private class SeniorSpecification : Specification<Candidate>
    {
        public override Expression<Func<Candidate, bool>> ToExpression() => c => c.YearsOfExperience >= 5;
    }

    private static readonly Candidate[] Candidates =
    [
        new("Junior", 1, true, false, true, false),
        new("Senior", 8, true, true, false, false),
        new("Specialist", 6, true, false, true, true),
        new("Newcomer", 0, false, false, false, false)
    ];

    private static Scorecard<Candidate> HiringScorecard()
    {
        return Scorecard.For<Candidate>()
            .Add(new SeniorSpecification(), 40, "Senior")
            .Add(Spec.Where<Candidate>(c => c.KnowsCSharp).Named("C#"), 30)
            .Add(c => c.KnowsSql, 20)
            .Add(c => c.IsRemote, 10, "Remote")
            .Add(c => c.HasGapInHistory, -15, "Gap penalty");
    }

    [Fact]
    public void Score_Should_Sum_The_Weights_Of_Satisfied_Criteria()
    {
        Scorecard<Candidate> scorecard = HiringScorecard();

        scorecard.Score(Candidates[0]).ShouldBe(40);   // C# + remote
        scorecard.Score(Candidates[1]).ShouldBe(90);   // senior + C# + SQL
        scorecard.Score(Candidates[2]).ShouldBe(65);   // senior + C# + remote - gap
        scorecard.Score(Candidates[3]).ShouldBe(0);
    }

    [Fact]
    public void MaxScore_Should_Ignore_Penalties()
    {
        HiringScorecard().MaxScore.ShouldBe(100);
    }

    [Fact]
    public void Evaluate_Should_Break_The_Score_Down_By_Criterion()
    {
        ScoreResult result = HiringScorecard().Evaluate(Candidates[2]);

        result.Score.ShouldBe(65);
        result.MaxScore.ShouldBe(100);
        result.Ratio.ShouldBe(0.65);
        result.Contributions.Select(c => c.Name).ShouldBe(["Senior", "C#", "KnowsSql", "Remote", "Gap penalty"]);
        result.Contributions.Select(c => c.Points).ShouldBe([40d, 30d, 0d, 10d, -15d]);
    }

    [Fact]
    public void Evaluate_And_Score_Should_Agree()
    {
        Scorecard<Candidate> scorecard = HiringScorecard();

        foreach (Candidate candidate in Candidates)
            scorecard.Evaluate(candidate).Score.ShouldBe(scorecard.Score(candidate));
    }

    [Fact]
    public void ToExpression_Should_Be_Usable_In_A_Query()
    {
        Expression<Func<Candidate, double>> score = HiringScorecard().ToExpression();

        var projected = Candidates.AsQueryable().Select(score).ToArray();

        projected.ShouldBe([40d, 90d, 65d, 0d]);
        score.ToString().ShouldNotContain("Invoke");
    }

    [Fact]
    public void Rank_Should_Order_A_Query_Best_First()
    {
        IOrderedQueryable<Candidate> ranked = HiringScorecard().Rank(Candidates.AsQueryable());

        ranked.Select(c => c.Name).ShouldBe(["Senior", "Specialist", "Junior", "Newcomer"]);
    }

    [Fact]
    public void Rank_Should_Return_Items_With_Their_Scores()
    {
        IReadOnlyList<(Candidate Item, double Score)> ranked = HiringScorecard().Rank(Candidates.ToList());

        ranked.Select(r => (r.Item.Name, r.Score)).ShouldBe(
        [
            ("Senior", 90d), ("Specialist", 65d), ("Junior", 40d), ("Newcomer", 0d)
        ]);
    }

    [Fact]
    public void AtLeast_Should_Produce_A_Specification_For_A_Minimum_Score()
    {
        ISpecification<Candidate> shortlist = HiringScorecard().AtLeast(60);

        Candidates.AsQueryable().Where(shortlist.ToExpression()).Select(c => c.Name).ShouldBe(["Senior", "Specialist"]);
        shortlist.IsSatisfiedBy(Candidates[0]).ShouldBeFalse();
        shortlist.And(Spec.Where<Candidate>(c => c.IsRemote)).IsSatisfiedBy(Candidates[2]).ShouldBeTrue();
    }

    [Fact]
    public void Score_Should_Reflect_Criteria_Added_After_The_First_Use()
    {
        Scorecard<Candidate> scorecard = Scorecard.For<Candidate>().Add(c => c.KnowsCSharp, 10);
        scorecard.Score(Candidates[1]).ShouldBe(10);

        scorecard.Add(c => c.KnowsSql, 5);

        scorecard.Score(Candidates[1]).ShouldBe(15);
    }

    [Fact]
    public void An_Empty_Scorecard_Should_Score_Zero()
    {
        Scorecard<Candidate> scorecard = Scorecard.For<Candidate>();

        scorecard.Score(Candidates[0]).ShouldBe(0);
        scorecard.Evaluate(Candidates[0]).Ratio.ShouldBe(0);
    }
}
