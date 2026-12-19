using System.Diagnostics;
using System.Linq.Expressions;
using Shouldly;

namespace Masterly.Specification.UnitTests;

/// <summary>break-it pass 6, area composition-p5-fixes: scorecard thresholds.</summary>
public class BreakItP6ScorecardTests(ITestOutputHelper output)
{
    private sealed class Applicant
    {
        public int Experience { get; set; }
        public bool HasDegree { get; set; }
        public bool IsVip { get; set; }
    }

    // ---- 1. a short-circuiting bonus that reaches an ENCLOSING threshold (two scorecards) ----
    [Fact]
    public void Threshold_Should_Agree_With_Its_Expression_When_A_Nested_Tier_Has_A_Vip_Or_Qualified_Bonus()
    {
        Scorecard<Applicant> eligibility = Scorecard.For<Applicant>()
            .Add(a => a.Experience >= 5, 10, "Experienced");
        Scorecard<Applicant> trust = Scorecard.For<Applicant>();
        ISpecification<Applicant> qualified = eligibility.AtLeast(15);
        ISpecification<Applicant> trusted = trust.AtLeast(5);
        ISpecification<Applicant> vip = Spec.Where<Applicant>(a => a.IsVip);
        trust.Add(vip.Or(qualified), 5, "VIP or already qualified");
        eligibility.Add(trusted, 5, "Trusted");

        Applicant applicant = new() { Experience = 7, IsVip = true };

        bool inMemory = qualified.IsSatisfiedBy(applicant);
        bool byExpression = new[] { applicant }.AsQueryable().Any(qualified.ToExpression());
        double score = eligibility.Score(applicant);
        output.WriteLine($"IsSatisfiedBy {inMemory}, expression {byExpression}, Score {score}");

        byExpression.ShouldBe(inMemory);
    }

    // The same on ONE scorecard: the BI-5.18 bonus (VIP or already qualified) next to an ordinary bonus tier.
    [Fact]
    public void Threshold_Should_Agree_With_Its_Expression_When_A_Vip_Or_Qualified_Bonus_Sits_Next_To_A_Tier()
    {
        Scorecard<Applicant> scorecard = Scorecard.For<Applicant>()
            .Add(a => a.Experience >= 5, 10, "Experienced");
        ISpecification<Applicant> qualified = scorecard.AtLeast(15);
        ISpecification<Applicant> vip = Spec.Where<Applicant>(a => a.IsVip);
        scorecard.Add(vip.Or(qualified), 5, "VIP or already qualified");
        scorecard.Add(scorecard.AtLeast(15), 5, "Tier");

        Applicant applicant = new() { Experience = 7, IsVip = true };

        bool inMemory = qualified.IsSatisfiedBy(applicant);
        bool byExpression = new[] { applicant }.AsQueryable().Any(qualified.ToExpression());
        output.WriteLine($"IsSatisfiedBy {inMemory}, expression {byExpression}, Score {scorecard.Score(applicant)}");

        byExpression.ShouldBe(inMemory);
    }

    // ---- 1b. BI-5.16 again: the bonus asks the composite through a delegate / a helper, not by a literal IsSatisfiedBy call ----
    [ThreadStatic]
    private static int t_depth;

    private static bool Ask(ISpecification<Applicant> specification, Applicant applicant)
    {
        // Stands in for the stack overflow: the recursion is cut here so that the test process survives.
        if (++t_depth > 300)
        {
            t_depth = 0;
            throw new InvalidOperationException("recursed 300 deep");
        }

        try
        {
            return specification.IsSatisfiedBy(applicant);
        }
        finally
        {
            if (t_depth > 0) t_depth--;
        }
    }

    [Fact]
    public void A_Bonus_That_Asks_The_Threshold_And_Vip_Through_A_Helper_Should_Score()
    {
        Scorecard<Applicant> scorecard = Scorecard.For<Applicant>()
            .Add(a => a.Experience >= 5, 10, "Experienced")
            .Add(a => a.HasDegree, 5, "Degree");
        ISpecification<Applicant> qualifiedVip = scorecard.AtLeast(15).And(Spec.Where<Applicant>(a => a.IsVip));

        scorecard.Add(a => Ask(qualifiedVip, a), 5, "Bonus");

        scorecard.Score(new Applicant { Experience = 7, HasDegree = true, IsVip = true }).ShouldBe(20);
    }

    [Fact]
    public void A_Bonus_That_Asks_The_Threshold_And_Vip_Through_A_Delegate_Should_Score()
    {
        Scorecard<Applicant> scorecard = Scorecard.For<Applicant>()
            .Add(a => a.Experience >= 5, 10, "Experienced")
            .Add(a => a.HasDegree, 5, "Degree");
        ISpecification<Applicant> qualifiedVip = scorecard.AtLeast(15).And(Spec.Where<Applicant>(a => a.IsVip));
        int depth = 0;
        // What "Func<Applicant, bool> isQualifiedVip = qualifiedVip.IsSatisfiedBy;" does, with a depth limit instead of a stack overflow.
        Func<Applicant, bool> isQualifiedVip = a =>
        {
            if (++depth > 300) { depth = 0; throw new InvalidOperationException("recursed 300 deep"); }
            try { return qualifiedVip.IsSatisfiedBy(a); } finally { if (depth > 0) depth--; }
        };

        scorecard.Add(a => isQualifiedVip(a), 5, "Bonus");

        scorecard.Score(new Applicant { Experience = 7, HasDegree = true, IsVip = true }).ShouldBe(20);
    }

    // ---- 2. a memoized threshold in a pair of scorecards that reward each other ----
    private static (Scorecard<Applicant> Experience, Scorecard<Applicant> Education, ISpecification<Applicant> Educated, ISpecification<Applicant> Experienced) Pair()
    {
        Scorecard<Applicant> experience = Scorecard.For<Applicant>();
        Scorecard<Applicant> education = Scorecard.For<Applicant>();
        ISpecification<Applicant> educated = education.AtLeast(5).Memoized();
        ISpecification<Applicant> experienced = experience.AtLeast(10).Memoized();
        experience.Add(educated, 1, "Educated").Add(a => a.Experience >= 5, 10, "Experienced");
        education.Add(a => a.HasDegree, 5, "Degree").Add(experienced, 5, "Experienced enough");
        return (experience, education, educated, experienced);
    }

    [Fact]
    public void Memoized_Thresholds_That_Reward_Each_Other_Should_Not_Depend_On_What_Was_Asked_First()
    {
        var one = Pair();
        Applicant first = new() { Experience = 7 };
        bool experiencedFirst = one.Experienced.IsSatisfiedBy(first);
        bool educatedAfter = one.Educated.IsSatisfiedBy(first);
        double experienceScoreOne = one.Experience.Score(first);
        double educationScoreOne = one.Education.Score(first);

        var two = Pair();
        Applicant second = new() { Experience = 7 };
        bool educatedFirst = two.Educated.IsSatisfiedBy(second);
        bool experiencedAfter = two.Experienced.IsSatisfiedBy(second);
        double experienceScoreTwo = two.Experience.Score(second);
        double educationScoreTwo = two.Education.Score(second);

        output.WriteLine($"experienced asked first: experienced {experiencedFirst}, educated {educatedAfter}, experience score {experienceScoreOne}, education score {educationScoreOne}");
        output.WriteLine($"educated asked first:    experienced {experiencedAfter}, educated {educatedFirst}, experience score {experienceScoreTwo}, education score {educationScoreTwo}");

        educatedAfter.ShouldBe(educatedFirst);
        experienceScoreOne.ShouldBe(experienceScoreTwo);
    }

    // ---- 3. cost of bonus tiers that are named / memoized (not directly the threshold object) ----
    private sealed class NodeCounter : ExpressionVisitor
    {
        public long Count { get; private set; }

        public override Expression? Visit(Expression? node)
        {
            if (node is not null) Count++;
            return base.Visit(node);
        }
    }

    [Theory]
    [InlineData("plain", 6)]
    [InlineData("plain", 8)]
    [InlineData("named", 6)]
    [InlineData("named", 8)]
    [InlineData("memoized", 8)]
    [InlineData("and", 4)]
    public void Wrapped_Bonus_Tiers_Cost(string kind, int tiers) => WrappedTiers(kind, tiers);

    // Each in its own test: the larger ones end the test process with a stack overflow.
    [Fact] public void And_Tiers_5() => WrappedTiers("and", 5);
    [Fact] public void And_Tiers_6() => WrappedTiers("and", 6);
    [Fact] public void And_Tiers_7() => WrappedTiers("and", 7);
    [Fact] public void And_Tiers_8() => WrappedTiers("and", 8);

    private void WrappedTiers(string kind, int tiers)
    {
        Scorecard<Applicant> scorecard = Scorecard.For<Applicant>()
            .Add(a => a.Experience >= 5, 10, "Experienced")
            .Add(a => a.HasDegree, 5, "Degree");
        ISpecification<Applicant> any = Spec.Where<Applicant>(a => a.Experience >= 0);
        for (int i = 0; i < tiers; i++)
        {
            ISpecification<Applicant> tier = scorecard.AtLeast(15 + 5 * i);
            tier = kind switch
            {
                "named" => tier.Named($"Tier {i + 1}"),
                "memoized" => tier.Memoized(),
                "and" => tier.And(any),
                _ => tier,
            };
            scorecard.Add(tier, 5, $"Tier {i + 1}");
        }

        Applicant applicant = new() { Experience = 7, HasDegree = true };
        Stopwatch watch = Stopwatch.StartNew();
        Expression<Func<Applicant, double>> expression = scorecard.ToExpression();
        long expressionMs = watch.ElapsedMilliseconds;
        NodeCounter counter = new();
        counter.Visit(expression);
        output.WriteLine($"{kind} x{tiers}: ToExpression() {expressionMs} ms, {counter.Count} nodes");
        Console.Error.WriteLine($"{kind} x{tiers}: ToExpression() {expressionMs} ms, {counter.Count} nodes");
        watch.Restart();
        double score = scorecard.Score(applicant);
        long firstScoreMs = watch.ElapsedMilliseconds;
        watch.Restart();
        scorecard.Score(new Applicant { Experience = 7, HasDegree = true });
        long scoreMs = watch.ElapsedMilliseconds;

        output.WriteLine($"{kind} x{tiers}: score {score}, ToExpression() {expressionMs} ms, {counter.Count} nodes, first Score() {firstScoreMs} ms, next Score() {scoreMs} ms");
        score.ShouldBe(15 + 5 * tiers);
        counter.Count.ShouldBeLessThan(100_000);
    }
}
