using System.Linq.Expressions;
using Shouldly;

namespace Masterly.Specification.UnitTests;

/// <summary>break-it pass 4, area composition-p3-fixes: the scorecard re-entry token.</summary>
public class BreakItP4ScorecardTierTests
{
    private sealed class Applicant
    {
        public int Experience { get; set; }
        public bool HasDegree { get; set; }
    }

    // Two tiers of bonus on one scorecard: +5 for reaching 15, and +5 more for reaching 20.
    // Base score 15 -> first tier reached -> 20 -> second tier reached -> 25.
    [Fact]
    public void Two_Bonus_Tiers_On_One_Scorecard_Should_Count_The_Lower_Tier_Towards_The_Higher_One()
    {
        Scorecard<Applicant> scorecard = Scorecard.For<Applicant>()
            .Add(a => a.Experience >= 5, 10, "Experienced")
            .Add(a => a.HasDegree, 5, "Degree");

        scorecard.Add(scorecard.AtLeast(15), 5, "Tier 1");
        scorecard.Add(scorecard.AtLeast(20), 5, "Tier 2");

        Applicant applicant = new() { Experience = 7, HasDegree = true };

        scorecard.Score(applicant).ShouldBe(25);
    }

    // The same without self-reference in the second tier: the tier-2 threshold is an AtLeast that is NOT a
    // criterion of the scorecard, so "other criteria score as before" should make it see tier 1.
    [Fact]
    public void An_Outside_Threshold_Should_See_A_Tier_Bonus()
    {
        Scorecard<Applicant> scorecard = Scorecard.For<Applicant>()
            .Add(a => a.Experience >= 5, 10, "Experienced")
            .Add(a => a.HasDegree, 5, "Degree");
        scorecard.Add(scorecard.AtLeast(15), 5, "Tier 1");

        Applicant applicant = new() { Experience = 7, HasDegree = true };

        scorecard.Score(applicant).ShouldBe(20);
        scorecard.AtLeast(20).IsSatisfiedBy(applicant).ShouldBeTrue();
    }

    // A criterion that mentions the threshold only as an alternative is dropped whole.
    [Fact]
    public void A_Criterion_That_Is_Only_Partly_The_Threshold_Should_Still_Score_Its_Other_Part()
    {
        Scorecard<Applicant> scorecard = Scorecard.For<Applicant>()
            .Add(a => a.Experience >= 5, 10, "Experienced");
        ISpecification<Applicant> degree = Spec.Where<Applicant>(a => a.HasDegree);
        scorecard.Add(degree.Or(scorecard.AtLeast(10)), 5, "Degree or experienced enough");

        Applicant applicant = new() { Experience = 1, HasDegree = true };

        scorecard.Score(applicant).ShouldBe(5);
        // 5 >= 5 by Score, so the threshold built on the same scorecard should agree.
        scorecard.AtLeast(5).IsSatisfiedBy(applicant).ShouldBe(scorecard.Score(applicant) >= 5);
    }

    // Evaluation-time self reference through a delegate.
    [Fact]
    public void Threshold_Reached_Through_A_Named_Wrapper_Should_Score()
    {
        Scorecard<Applicant> scorecard = Scorecard.For<Applicant>()
            .Add(a => a.Experience >= 5, 10, "Experienced")
            .Add(a => a.HasDegree, 5, "Degree");
        scorecard.Add(scorecard.AtLeast(15).Named("Qualified").Memoized(), 5);

        Applicant applicant = new() { Experience = 7, HasDegree = true };
        scorecard.Score(applicant).ShouldBe(20);
        new[] { applicant }.AsQueryable().Select(scorecard.ToExpression()).ShouldBe([20d]);
        scorecard.Evaluate(applicant).Score.ShouldBe(20);
    }

    [Fact]
    public async Task Threshold_Evaluated_On_Many_Threads_Should_Agree()
    {
        Scorecard<Applicant> scorecard = Scorecard.For<Applicant>()
            .Add(a => a.Experience >= 5, 10, "Experienced")
            .Add(a => a.HasDegree, 5, "Degree");
        ISpecification<Applicant> bonus = scorecard.AtLeast(15);
        scorecard.Add(bonus, 5, "Bonus");
        Applicant applicant = new() { Experience = 7, HasDegree = true };

        Task<double>[] tasks = Enumerable.Range(0, 64).Select(_ => Task.Run(async () =>
        {
            double total = 0;
            for (int i = 0; i < 50; i++)
            {
                total = scorecard.Score(applicant);
                if (total != 20) return total;
                await Task.Yield();
                if (!bonus.IsSatisfiedBy(applicant)) return -1;
            }
            return total;
        })).ToArray();

        (await Task.WhenAll(tasks)).ShouldAllBe(s => s == 20);
    }

    // Two scorecards that reward each other's threshold. education.AtLeast(6) is not a criterion of the
    // education scorecard, yet it disagrees with education.Score.
    [Fact]
    public void A_Threshold_Should_Agree_With_The_Score_Of_Its_Own_Scorecard_When_Two_Scorecards_Reward_Each_Other()
    {
        Scorecard<Applicant> experience = Scorecard.For<Applicant>().Add(a => a.Experience >= 5, 10, "Experienced");
        Scorecard<Applicant> education = Scorecard.For<Applicant>().Add(a => a.HasDegree, 5, "Degree");
        ISpecification<Applicant> educated = education.AtLeast(6);
        experience.Add(educated, 1, "Educated");
        education.Add(experience.AtLeast(10), 1, "Experienced enough");

        Applicant applicant = new() { Experience = 7, HasDegree = true };

        education.Score(applicant).ShouldBe(6);
        educated.IsSatisfiedBy(applicant).ShouldBe(education.Score(applicant) >= 6);
    }

    // The same scorecards: two AtLeast(6) specifications of one scorecard, asked about one applicant.
    [Fact]
    public void Two_Equal_Thresholds_Of_One_Scorecard_Should_Give_The_Same_Answer()
    {
        Scorecard<Applicant> experience = Scorecard.For<Applicant>().Add(a => a.Experience >= 5, 10, "Experienced");
        Scorecard<Applicant> education = Scorecard.For<Applicant>().Add(a => a.HasDegree, 5, "Degree");
        ISpecification<Applicant> educated = education.AtLeast(6);
        experience.Add(educated, 1, "Educated");
        education.Add(experience.AtLeast(10), 1, "Experienced enough");

        Applicant applicant = new() { Experience = 7, HasDegree = true };

        educated.IsSatisfiedBy(applicant).ShouldBe(education.AtLeast(6).IsSatisfiedBy(applicant));
    }
}
