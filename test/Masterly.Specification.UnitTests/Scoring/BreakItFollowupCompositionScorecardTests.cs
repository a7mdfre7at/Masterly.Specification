using Shouldly;

namespace Masterly.Specification.UnitTests;

/// <summary>break-it follow-ups, composition lane: scorecard thresholds.</summary>
public class BreakItFollowupCompositionScorecardTests(ITestOutputHelper output)
{
    private sealed class Applicant
    {
        public int Experience { get; set; }
        public bool HasDegree { get; set; }
        public bool IsVip { get; set; }
    }

    // ---- FC1: a bonus that reaches the threshold through a helper reading a static field ----

    private static ISpecification<Applicant>? s_qualifiedVip;

    [ThreadStatic]
    private static int t_depth;

    // Asks the composite it reads from a static field, so the criterion's expression holds no specification. Throws
    // at 300 levels instead of overflowing the stack.
    private static bool IsQualifiedVip(Applicant applicant)
    {
        if (++t_depth > 300)
        {
            t_depth = 0;
            throw new InvalidOperationException("recursed 300 deep");
        }

        try
        {
            return s_qualifiedVip!.IsSatisfiedBy(applicant);
        }
        finally
        {
            if (t_depth > 0)
                t_depth--;
        }
    }

    [Fact]
    public void A_Bonus_That_Asks_The_Threshold_Through_A_Static_Field_Should_Score()
    {
        Scorecard<Applicant> scorecard = Scorecard.For<Applicant>()
            .Add(a => a.Experience >= 5, 10, "Experienced")
            .Add(a => a.HasDegree, 5, "Degree");
        s_qualifiedVip = scorecard.AtLeast(15).And(Spec.Where<Applicant>(a => a.IsVip));
        scorecard.Add(a => IsQualifiedVip(a), 5, "Bonus");
        ISpecification<Applicant> top = scorecard.AtLeast(20);
        Applicant applicant = new() { Experience = 7, HasDegree = true, IsVip = true };

        double score = scorecard.Score(applicant);
        bool inMemory = top.IsSatisfiedBy(applicant);
        bool byExpression = new[] { applicant }.AsQueryable().Any(top.ToExpression());
        output.WriteLine($"Score {score}, IsSatisfiedBy {inMemory}, expression {byExpression}");

        score.ShouldBe(20);
        inMemory.ShouldBeTrue();
        byExpression.ShouldBeTrue();
    }

    // ---- FC2: scoring with bonus tiers combined with And does not rebuild their expressions every time ----

    // About 600 KB when the tiers are evaluated in memory, about 87 MB when each is rebuilt as an expression (net11.0).
    private const long MaxScoreAllocation = 6_000_000;

    [Fact]
    public void Repeated_Score_With_And_Composed_Tiers_Should_Not_Rebuild_Their_Expressions()
    {
        Scorecard<Applicant> scorecard = Scorecard.For<Applicant>()
            .Add(a => a.Experience >= 5, 10, "Experienced")
            .Add(a => a.HasDegree, 5, "Degree");
        ISpecification<Applicant> any = Spec.Where<Applicant>(a => a.Experience >= 0);
        for (int i = 0; i < 8; i++)
            scorecard.Add(scorecard.AtLeast(15 + 5 * i).And(any), 5, $"Tier {i + 1}");

        scorecard.Score(new Applicant { Experience = 7, HasDegree = true }).ShouldBe(55);
        Applicant applicant = new() { Experience = 7, HasDegree = true };
        long before = GC.GetAllocatedBytesForCurrentThread();
        double score = scorecard.Score(applicant);
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        output.WriteLine($"second Score() allocated {allocated:N0} bytes");

        score.ShouldBe(55);
        allocated.ShouldBeLessThan(MaxScoreAllocation);
    }

    // Tiers combined with Or and Not, and a tier left in a subclass of And, score as the score expression does.
    [Theory]
    [InlineData(0, false)]
    [InlineData(7, false)]
    [InlineData(7, true)]
    public void Score_With_Or_And_Not_Composed_Tiers_Should_Agree_With_The_Score_Expression(int experience, bool vip)
    {
        Scorecard<Applicant> scorecard = Scorecard.For<Applicant>()
            .Add(a => a.Experience >= 5, 10, "Experienced")
            .Add(a => a.HasDegree, 5, "Degree");
        ISpecification<Applicant> isVip = Spec.Where<Applicant>(a => a.IsVip);
        scorecard.Add(scorecard.AtLeast(15).Or(isVip), 5, "Qualified or VIP");
        scorecard.Add(scorecard.AtLeast(10).Not(), 3, "Not experienced");
        scorecard.Add(new SubclassedAnd(scorecard.AtLeast(10), isVip), 2, "Experienced VIP");
        Applicant applicant = new() { Experience = experience, HasDegree = true, IsVip = vip };

        double score = scorecard.Score(applicant);
        double byExpression = scorecard.ToExpression().Compile()(applicant);
        output.WriteLine($"Score {score}, expression {byExpression}");

        score.ShouldBe(byExpression);
        scorecard.Evaluate(applicant).Score.ShouldBe(byExpression);
    }

    // A tier at the bottom of a long And chain: the chain is followed while the stack allows, then evaluated whole.
    [Fact]
    public void Score_With_A_Tier_At_The_Bottom_Of_A_Long_And_Chain_Should_Agree_With_The_Score_Expression()
    {
        Scorecard<Applicant> scorecard = Scorecard.For<Applicant>().Add(a => a.Experience >= 5, 10, "Experienced");
        ISpecification<Applicant> any = Spec.Where<Applicant>(a => a.Experience >= 0);
        ISpecification<Applicant> chain = scorecard.AtLeast(10);
        for (int i = 0; i < 50_000; i++)
            chain = chain.And(any);

        scorecard.Add(chain, 5, "Long chain");
        Applicant applicant = new() { Experience = 7 };

        scorecard.Score(applicant).ShouldBe(15);
        scorecard.Score(new Applicant()).ShouldBe(0);
    }

    private sealed class SubclassedAnd(ISpecification<Applicant> left, ISpecification<Applicant> right) : AndSpecification<Applicant>(left, right);

    // ---- FC5: only criteria handed an object of type T are guarded; these two still are ----

    private sealed class Member
    {
        public int Experience { get; set; }
        public bool IsVip { get; set; }
        public List<Member> Team { get; } = [];
    }

    // Through a method group, the threshold is asked about every member of a team that includes the member itself.
    [Fact]
    public void A_Bonus_That_Asks_The_Threshold_About_A_Team_Including_The_Object_Should_Score()
    {
        Scorecard<Member> scorecard = Scorecard.For<Member>().Add(m => m.Experience >= 5, 10, "Experienced");
        ISpecification<Member> qualifiedVip = scorecard.AtLeast(10).And(Spec.Where<Member>(m => m.IsVip));
        scorecard.Add(m => m.Team.Any(qualifiedVip.IsSatisfiedBy), 5, "In a team with a qualified VIP");
        Member member = new() { Experience = 7, IsVip = true };
        member.Team.Add(member);

        scorecard.Score(member).ShouldBe(15);
        scorecard.AtLeast(15).IsSatisfiedBy(member).ShouldBeTrue();
    }

    // The criterion does not depend on the row, but asks the threshold about a captured object, which can be the
    // object being scored.
    [Fact]
    public void A_Bonus_That_Asks_The_Threshold_About_A_Captured_Object_Should_Score_That_Object()
    {
        Applicant boss = new() { Experience = 7, HasDegree = true, IsVip = true };
        Scorecard<Applicant> scorecard = Scorecard.For<Applicant>()
            .Add(a => a.Experience >= 5, 10, "Experienced")
            .Add(a => a.HasDegree, 5, "Degree");
        ISpecification<Applicant> qualifiedVip = scorecard.AtLeast(15).And(Spec.Where<Applicant>(a => a.IsVip));
        scorecard.Add(a => qualifiedVip.IsSatisfiedBy(boss), 5, "The boss is a qualified VIP");

        scorecard.Score(boss).ShouldBe(20);
        scorecard.AtLeast(20).IsSatisfiedBy(boss).ShouldBeTrue();
    }

    // ---- FC3: a memoized threshold computed under a cut made in a threshold's expression ----

    // Three thresholds in a cycle, A -> P -> M -> A, where M is memoized and A is evaluated through its expression
    // (a composite of it), whose bonus asks P. Asked on its own, M reaches A, A's bonus reaches P, and P leaves out
    // its criterion M (asked again), so A and M are satisfied. Asked from inside A, M reaches A again, and A's
    // expression leaves out its bonus instead, so M's answer there depends on A being asked outside it.
    private static (ISpecification<Applicant> A, ISpecification<Applicant> M) Cycle(bool cached)
    {
        ISpecification<Applicant> any = Spec.Where<Applicant>(a => a.Experience >= 0);
        Scorecard<Applicant> a = Scorecard.For<Applicant>();
        Scorecard<Applicant> p = Scorecard.For<Applicant>();
        Scorecard<Applicant> b = Scorecard.For<Applicant>();
        ISpecification<Applicant> passing = p.AtLeast(10);
        ISpecification<Applicant> memoized = b.AtLeast(5).Memoized();

        // P asks M before the criterion that reaches its threshold, so it does not stop before asking it.
        a.Add(x => passing.IsSatisfiedBy(x), 5, "Passing");
        ISpecification<Applicant> composite = a.AtLeast(5).And(any);
        ISpecification<Applicant> viaExpression = cached ? composite.Cached() : composite;
        p.Add(memoized, 1, "Memoized").Add(x => x.Experience >= 5, 10, "Experienced");
        b.Add(x => viaExpression.IsSatisfiedBy(x), 5, "A");
        return (viaExpression, memoized);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Memoized_Threshold_Should_Not_Cache_An_Answer_Cut_In_Another_Thresholds_Expression(bool cached)
    {
        (ISpecification<Applicant> a, ISpecification<Applicant> m) = Cycle(cached);
        Applicant applicant = new() { Experience = 7 };
        bool alone = m.IsSatisfiedBy(applicant);

        (a, m) = Cycle(cached);
        applicant = new() { Experience = 7 };
        bool aFirst = a.IsSatisfiedBy(applicant);
        bool afterwards = m.IsSatisfiedBy(applicant);

        output.WriteLine($"M asked alone {alone}; A asked first {aFirst}, then M {afterwards}");
        afterwards.ShouldBe(alone);
    }
}
