using Shouldly;

namespace Masterly.Specification.UnitTests;

/// <summary>
/// break-it pass 7, scorecard-memoize: the thresholds "being built" for the object a threshold measures leak into
/// the expression of a composite that is asked about ANOTHER object while that threshold is evaluated or built.
/// </summary>
public class BreakItP7ScorecardContextLeakTests(ITestOutputHelper output)
{
    private sealed class Applicant
    {
        public string Name { get; set; } = "";
        public int Experience { get; set; }
        public bool HasDegree { get; set; }
        public bool IsVip { get; set; }
        public Applicant? Referrer { get; set; }
    }

    private static readonly ISpecification<Applicant> Vip = Spec.Where<Applicant>(a => a.IsVip);

    private static Scorecard<Applicant> Card()
    {
        return Scorecard.For<Applicant>()
            .Add(a => a.Experience >= 5, 10, "Experienced")
            .Add(a => a.HasDegree, 5, "Degree");
    }

    private static (Applicant Referrer, Applicant Referred) People()
    {
        Applicant referrer = new() { Name = "referrer", Experience = 7, HasDegree = true, IsVip = true };
        Applicant referred = new() { Name = "referred", Experience = 7, Referrer = referrer };
        return (referrer, referred);
    }

    private void Check(Scorecard<Applicant> scorecard, ISpecification<Applicant> qualified, Applicant referred)
    {
        double score = scorecard.Score(referred);
        bool inMemory = qualified.IsSatisfiedBy(referred);
        bool byExpression = new[] { referred }.AsQueryable().Any(qualified.ToExpression());
        output.WriteLine($"Score {score}, IsSatisfiedBy {inMemory}, expression {byExpression}");

        // Experienced (10) + referred by a qualified VIP (5) = 15. The referrer is another object, so the referral is
        // "evaluated normally" and counts towards the threshold.
        score.ShouldBe(15);
        inMemory.ShouldBeTrue();
        byExpression.ShouldBeTrue();
    }

    // Control: the README's referral bonus, with the VIP test written beside the threshold.
    [Fact]
    public void Control_A_Referral_Bonus_That_Asks_The_Threshold_About_The_Referrer_Should_Count()
    {
        Scorecard<Applicant> scorecard = Card();
        ISpecification<Applicant> qualified = scorecard.AtLeast(15);
        scorecard.Add(a => a.Referrer != null && qualified.IsSatisfiedBy(a.Referrer) && a.Referrer.IsVip, 5, "Referred by a qualified VIP");
        (_, Applicant referred) = People();

        Check(scorecard, qualified, referred);
    }

    // The same bonus asking a composite of the threshold about the referrer.
    [Fact]
    public void A_Referral_Bonus_That_Asks_A_Composite_Of_The_Threshold_About_The_Referrer_Should_Count()
    {
        Scorecard<Applicant> scorecard = Card();
        ISpecification<Applicant> qualified = scorecard.AtLeast(15);
        ISpecification<Applicant> qualifiedVip = qualified.And(Vip);
        scorecard.Add(a => a.Referrer != null && qualifiedVip.IsSatisfiedBy(a.Referrer), 5, "Referred by a qualified VIP");
        (Applicant referrer, Applicant referred) = People();

        qualifiedVip.IsSatisfiedBy(referrer).ShouldBeTrue();
        Check(scorecard, qualified, referred);
    }

    // The same with Not: a bonus for a referrer who is NOT yet qualified.
    [Fact]
    public void A_Referral_Bonus_That_Asks_A_Negated_Threshold_About_The_Referrer_Should_Count()
    {
        Scorecard<Applicant> scorecard = Card();
        ISpecification<Applicant> qualified = scorecard.AtLeast(15);
        ISpecification<Applicant> notQualified = qualified.Not();
        scorecard.Add(a => a.Referrer != null && notQualified.IsSatisfiedBy(a.Referrer), 5, "Referred by a newcomer");
        Applicant referrer = new() { Name = "newcomer", Experience = 1 };
        Applicant referred = new() { Name = "referred", Experience = 7, Referrer = referrer };

        notQualified.IsSatisfiedBy(referrer).ShouldBeTrue();
        Check(scorecard, qualified, referred);
    }

    // The condition of OnlyWhen(Func<bool>) asks a composite of the threshold about the manager: it should get the
    // answer it gets anywhere else.
    [Fact]
    public void A_Condition_That_Asks_A_Composite_Of_The_Threshold_About_Another_Object_Should_Get_The_Same_Answer_As_Outside()
    {
        Scorecard<Applicant> scorecard = Scorecard.For<Applicant>().Add(a => a.Experience >= 5, 10, "Experienced");
        ISpecification<Applicant> qualified = scorecard.AtLeast(10);
        ISpecification<Applicant> qualifiedVip = qualified.And(Vip);
        Applicant manager = new() { Name = "manager", Experience = 9, IsVip = true };
        List<string> answers = [];
        scorecard.Add(Spec.Where<Applicant>(a => a.HasDegree).OnlyWhen(() =>
        {
            try
            {
                bool answer = qualifiedVip.IsSatisfiedBy(manager);
                answers.Add(answer.ToString());
                return answer;
            }
            catch (Exception exception)
            {
                answers.Add(exception.GetType().Name);
                throw;
            }
        }), -100, "Penalty for a degree while the manager is a qualified VIP");

        Applicant applicant = new() { Name = "applicant", Experience = 7, HasDegree = true };
        qualifiedVip.IsSatisfiedBy(manager).ShouldBeTrue();
        answers.Clear();

        double score = scorecard.Score(applicant);
        bool inMemory = qualified.IsSatisfiedBy(applicant);
        bool byExpression = new[] { applicant }.AsQueryable().Any(qualified.ToExpression());
        output.WriteLine($"Score {score}, IsSatisfiedBy {inMemory}, expression {byExpression}; the condition answered: {string.Join(", ", answers)}");

        // 10 - 100: the applicant is not qualified.
        score.ShouldBe(-90);
        inMemory.ShouldBeFalse();
        byExpression.ShouldBeFalse();
    }
}
