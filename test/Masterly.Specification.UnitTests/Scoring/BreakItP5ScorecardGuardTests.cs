using System.Linq.Expressions;
using Shouldly;

namespace Masterly.Specification.UnitTests;

/// <summary>break-it pass 5, area composition-p4-fixes: the evaluation-time guard of a scorecard threshold.</summary>
public class BreakItP5ScorecardGuardTests(ITestOutputHelper output)
{
    private sealed class Applicant
    {
        public string Name { get; set; } = "";
        public int Experience { get; set; }
        public bool HasDegree { get; set; }
        public Applicant? Referrer { get; set; }
        public List<Applicant> Team { get; set; } = [];
    }

    // ---- 1. the threshold asked about ANOTHER object while it is evaluating ----
    // A referral bonus: +5 when the applicant's referrer is qualified. Nothing refers to itself here.
    [Fact]
    public void Threshold_Should_Agree_With_Score_When_A_Bonus_Asks_It_About_The_Referrer()
    {
        Scorecard<Applicant> scorecard = Scorecard.For<Applicant>()
            .Add(a => a.Experience >= 5, 10, "Experienced")
            .Add(a => a.HasDegree, 5, "Degree");
        ISpecification<Applicant> qualified = scorecard.AtLeast(15);
        scorecard.Add(a => a.Referrer != null && qualified.IsSatisfiedBy(a.Referrer), 5, "Referred by a qualified applicant");

        Applicant referrer = new() { Name = "referrer", Experience = 7, HasDegree = true };
        Applicant applicant = new() { Name = "applicant", Experience = 7, Referrer = referrer };

        double score = scorecard.Score(applicant);
        bool inMemory = qualified.IsSatisfiedBy(applicant);
        bool byExpression = new[] { applicant }.AsQueryable().Any(qualified.ToExpression());
        bool byAnEqualThreshold = scorecard.AtLeast(15).IsSatisfiedBy(applicant);
        output.WriteLine($"Score {score}, IsSatisfiedBy {inMemory}, expression {byExpression}, an equal threshold {byAnEqualThreshold}");

        score.ShouldBe(15);
        inMemory.ShouldBe(score >= 15);
    }

    [Fact]
    public void Threshold_Should_Agree_With_Its_Expression_When_A_Bonus_Asks_It_About_The_Referrer()
    {
        Scorecard<Applicant> scorecard = Scorecard.For<Applicant>()
            .Add(a => a.Experience >= 5, 10, "Experienced")
            .Add(a => a.HasDegree, 5, "Degree");
        ISpecification<Applicant> qualified = scorecard.AtLeast(15);
        scorecard.Add(a => a.Referrer != null && qualified.IsSatisfiedBy(a.Referrer), 5, "Referred by a qualified applicant");

        Applicant referrer = new() { Name = "referrer", Experience = 7, HasDegree = true };
        Applicant applicant = new() { Name = "applicant", Experience = 7, Referrer = referrer };

        qualified.IsSatisfiedBy(applicant).ShouldBe(new[] { applicant }.AsQueryable().Any(qualified.ToExpression()));
    }

    // A chain of three: the grand-referrer qualifies on merit, the referrer through the bonus, and so the applicant.
    [Fact]
    public void Score_Should_Follow_A_Chain_Of_Referrers()
    {
        Scorecard<Applicant> scorecard = Scorecard.For<Applicant>()
            .Add(a => a.Experience >= 5, 10, "Experienced")
            .Add(a => a.HasDegree, 5, "Degree");
        ISpecification<Applicant> qualified = scorecard.AtLeast(15);
        scorecard.Add(a => a.Referrer != null && qualified.IsSatisfiedBy(a.Referrer), 5, "Referred by a qualified applicant");

        Applicant grand = new() { Name = "grand", Experience = 7, HasDegree = true };
        Applicant referrer = new() { Name = "referrer", Experience = 7, Referrer = grand };
        Applicant applicant = new() { Name = "applicant", Experience = 7, Referrer = referrer };

        scorecard.Score(grand).ShouldBe(15);
        scorecard.Score(referrer).ShouldBe(15);
        // The referrer scores 15, so is qualified, so the applicant earns the bonus.
        scorecard.Score(applicant).ShouldBe(15);
    }

    // ---- 2. two memoized thresholds that reward each other, evaluated on two threads ----
    private sealed class Gate : Specification<Applicant>
    {
        [ThreadStatic]
        public static Gate? Mine;

        public Barrier Barrier { get; init; } = null!;

        public override Expression<Func<Applicant, bool>> ToExpression() => a => true;

        public override bool IsSatisfiedBy(Applicant obj)
        {
            if (ReferenceEquals(Mine, this))
            {
                Mine = null;
                Barrier.SignalAndWait(TimeSpan.FromSeconds(10));
            }

            return true;
        }
    }

    [Fact]
    public void Two_Memoized_Thresholds_That_Reward_Each_Other_Should_Not_Deadlock()
    {
        Barrier barrier = new(2);
        Gate experienceGate = new() { Barrier = barrier };
        Gate educationGate = new() { Barrier = barrier };

        Scorecard<Applicant> experience = Scorecard.For<Applicant>().Add(a => a.Experience >= 5, 10, "Experienced").Add(experienceGate, 0, "gate");
        Scorecard<Applicant> education = Scorecard.For<Applicant>().Add(a => a.HasDegree, 5, "Degree").Add(educationGate, 0, "gate");
        experience.Add(education.AtLeast(5).Memoized(), 1, "Educated");
        education.Add(experience.AtLeast(10).Memoized(), 1, "Experienced enough");

        Applicant applicant = new() { Experience = 7, HasDegree = true };
        double experienceScore = -1, educationScore = -1;

        // Each thread stops once, inside the other scorecard's threshold, until the other thread is inside its own.
        Thread first = new(() => { Gate.Mine = educationGate; experienceScore = experience.Score(applicant); }) { IsBackground = true };
        Thread second = new(() => { Gate.Mine = experienceGate; educationScore = education.Score(applicant); }) { IsBackground = true };
        first.Start();
        second.Start();

        bool finished = first.Join(TimeSpan.FromSeconds(20)) & second.Join(TimeSpan.FromSeconds(20));
        output.WriteLine($"finished {finished}, experience {experienceScore}, education {educationScore}");

        finished.ShouldBeTrue();
    }

    // The same without any gate: only timing decides.
    [Fact]
    public void Two_Memoized_Thresholds_That_Reward_Each_Other_Should_Not_Deadlock_Under_Load()
    {
        Scorecard<Applicant> experience = Scorecard.For<Applicant>().Add(a => a.Experience >= 5, 10, "Experienced");
        Scorecard<Applicant> education = Scorecard.For<Applicant>().Add(a => a.HasDegree, 5, "Degree");
        experience.Add(education.AtLeast(5).Memoized(), 1, "Educated");
        education.Add(experience.AtLeast(10).Memoized(), 1, "Experienced enough");

        experience.Score(new Applicant { Experience = 7, HasDegree = true });
        education.Score(new Applicant { Experience = 7, HasDegree = true });

        Applicant[] applicants = Enumerable.Range(0, 20000).Select(_ => new Applicant { Experience = 7, HasDegree = true }).ToArray();
        int firstAt = 0, secondAt = 0;
        Thread first = new(() => { for (; firstAt < applicants.Length; firstAt++) experience.Score(applicants[firstAt]); }) { IsBackground = true };
        Thread second = new(() => { for (; secondAt < applicants.Length; secondAt++) education.Score(applicants[secondAt]); }) { IsBackground = true };
        first.Start();
        second.Start();

        bool finished = first.Join(TimeSpan.FromSeconds(30)) & second.Join(TimeSpan.FromSeconds(30));
        output.WriteLine($"finished {finished}; first thread at {firstAt}, second at {secondAt} of {applicants.Length}");

        finished.ShouldBeTrue();
    }

    // ---- 3. cost of bonus tiers ----
    [Fact]
    public void Eight_Bonus_Tiers_Should_Score_Quickly_And_Stay_Small()
    {
        Scorecard<Applicant> scorecard = Scorecard.For<Applicant>()
            .Add(a => a.Experience >= 5, 10, "Experienced")
            .Add(a => a.HasDegree, 5, "Degree");
        for (int i = 0; i < 8; i++)
            scorecard.Add(scorecard.AtLeast(15 + 5 * i), 5, $"Tier {i + 1}");

        Applicant applicant = new() { Experience = 7, HasDegree = true };
        scorecard.Score(applicant).ShouldBe(55);

        System.Diagnostics.Stopwatch watch = System.Diagnostics.Stopwatch.StartNew();
        scorecard.Score(applicant);
        long scoreMs = watch.ElapsedMilliseconds;

        NodeCounter counter = new();
        counter.Visit(scorecard.ToExpression());
        output.WriteLine($"8 tiers: Score() {scoreMs} ms for one applicant, expression of {counter.Count} nodes");

        counter.Count.ShouldBeLessThan(100_000);
        scoreMs.ShouldBeLessThan(200);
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
}
