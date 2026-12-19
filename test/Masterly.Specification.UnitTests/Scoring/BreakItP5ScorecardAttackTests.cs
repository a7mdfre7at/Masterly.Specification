using System.Diagnostics;
using System.Linq.Expressions;
using Shouldly;

namespace Masterly.Specification.UnitTests;

/// <summary>break-it pass 5, area composition-p4-fixes: scorecard thresholds.</summary>
public class BreakItP5ScorecardAttackTests(ITestOutputHelper output)
{
    private sealed class Applicant
    {
        public int Experience { get; set; }
        public bool HasDegree { get; set; }
        public bool IsVip { get; set; }
    }

    private static Scorecard<Applicant> Tiers(int tiers)
    {
        Scorecard<Applicant> scorecard = Scorecard.For<Applicant>()
            .Add(a => a.Experience >= 5, 10, "Experienced")
            .Add(a => a.HasDegree, 5, "Degree");
        for (int i = 0; i < tiers; i++)
            scorecard.Add(scorecard.AtLeast(15 + 5 * i), 5, $"Tier {i + 1}");
        return scorecard;
    }

    // ---- 1. cost of bonus tiers ----
    [Theory]
    [InlineData(2)]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(6)]
    [InlineData(7)]
    [InlineData(8)]
    public void Score_With_Bonus_Tiers_Cost(int tiers)
    {
        Scorecard<Applicant> scorecard = Tiers(tiers);
        Applicant applicant = new() { Experience = 7, HasDegree = true };

        scorecard.Score(applicant); // warm up: compile the criteria
        Stopwatch watch = Stopwatch.StartNew();
        double score = scorecard.Score(applicant);
        long scoreMs = watch.ElapsedMilliseconds;

        watch.Restart();
        Expression<Func<Applicant, double>> expression = scorecard.ToExpression();
        long expressionMs = watch.ElapsedMilliseconds;
        NodeCounter counter = new();
        counter.Visit(expression);

        output.WriteLine($"{tiers} tiers: score {score}, Score() {scoreMs} ms, ToExpression() {expressionMs} ms, {counter.Count} nodes");
        score.ShouldBe(15 + 5 * tiers);
    }

    private sealed class NodeCounter : ExpressionVisitor
    {
        public long Count { get; private set; }

        public override Expression? Visit(Expression? node)
        {
            if (node is not null) Count++;
            return base.Visit(node);
        }
    }

    // ---- 2. a memoized higher tier ----
    [Fact]
    public void A_Memoized_Higher_Tier_Should_Score_As_The_Plain_One()
    {
        Scorecard<Applicant> plain = Scorecard.For<Applicant>()
            .Add(a => a.Experience >= 5, 10, "Experienced")
            .Add(a => a.HasDegree, 5, "Degree");
        plain.Add(plain.AtLeast(15), 5, "Tier 1");
        plain.Add(plain.AtLeast(20), 5, "Tier 2");

        Scorecard<Applicant> memoized = Scorecard.For<Applicant>()
            .Add(a => a.Experience >= 5, 10, "Experienced")
            .Add(a => a.HasDegree, 5, "Degree");
        memoized.Add(memoized.AtLeast(15), 5, "Tier 1");
        memoized.Add(memoized.AtLeast(20).Memoized(), 5, "Tier 2");

        Applicant applicant = new() { Experience = 7, HasDegree = true };

        plain.Score(applicant).ShouldBe(25);
        memoized.Score(applicant).ShouldBe(25);
    }

    [Fact]
    public void A_Memoized_Higher_Tier_Should_Not_Depend_On_What_Was_Asked_First()
    {
        Applicant first = new() { Experience = 7, HasDegree = true };
        Applicant second = new() { Experience = 7, HasDegree = true };

        Scorecard<Applicant> scorecard = Scorecard.For<Applicant>()
            .Add(a => a.Experience >= 5, 10, "Experienced")
            .Add(a => a.HasDegree, 5, "Degree");
        scorecard.Add(scorecard.AtLeast(15), 5, "Tier 1");
        ISpecification<Applicant> tier2 = scorecard.AtLeast(20).Memoized();
        scorecard.Add(tier2, 5, "Tier 2");

        // For one applicant the tier is asked directly first, for the other the score is.
        bool asked = tier2.IsSatisfiedBy(first);
        double scoreOfFirst = scorecard.Score(first);
        double scoreOfSecond = scorecard.Score(second);
        output.WriteLine($"tier asked first: {asked}, score {scoreOfFirst}; score asked first: {scoreOfSecond}, tier then {tier2.IsSatisfiedBy(second)}");

        scoreOfSecond.ShouldBe(scoreOfFirst);
    }

    // ---- 3. a criterion that short-circuits before it reaches the threshold ----
    [Fact]
    public void Threshold_Should_Agree_With_Its_Expression_When_A_Bonus_Is_Vip_OrElse_Qualified()
    {
        Scorecard<Applicant> scorecard = Scorecard.For<Applicant>()
            .Add(a => a.Experience >= 5, 10, "Experienced");
        ISpecification<Applicant> qualified = scorecard.AtLeast(5);
        ISpecification<Applicant> vip = Spec.Where<Applicant>(a => a.IsVip);
        scorecard.Add(vip.OrElse(() => qualified), 5, "VIP or already qualified");

        Applicant applicant = new() { Experience = 1, IsVip = true };

        bool inMemory = qualified.IsSatisfiedBy(applicant);
        bool byExpression = new[] { applicant }.AsQueryable().Any(qualified.ToExpression());
        output.WriteLine($"IsSatisfiedBy {inMemory}, expression {byExpression}, score {scorecard.Score(applicant)}");

        byExpression.ShouldBe(inMemory);
    }

    [Fact]
    public void Threshold_Should_Agree_With_Its_Expression_When_A_Bonus_Is_Conditional()
    {
        Scorecard<Applicant> scorecard = Scorecard.For<Applicant>()
            .Add(a => a.Experience >= 5, 10, "Experienced");
        ISpecification<Applicant> qualified = scorecard.AtLeast(5);
        ISpecification<Applicant> degree = Spec.Where<Applicant>(a => a.HasDegree);
        // VIPs get the bonus for a degree, everybody else for being qualified already.
        scorecard.Add(new ConditionalSpecification<Applicant>(a => a.IsVip, degree, qualified), 5, "Bonus");

        Applicant applicant = new() { Experience = 1, IsVip = true, HasDegree = true };

        bool inMemory = qualified.IsSatisfiedBy(applicant);
        bool byExpression = new[] { applicant }.AsQueryable().Any(qualified.ToExpression());
        output.WriteLine($"IsSatisfiedBy {inMemory}, expression {byExpression}, score {scorecard.Score(applicant)}");

        byExpression.ShouldBe(inMemory);
    }
}
