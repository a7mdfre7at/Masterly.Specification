using System.Diagnostics;
using System.Linq.Expressions;
using Shouldly;

namespace Masterly.Specification.UnitTests;

/// <summary>break-it pass 6, area composition-p5-fixes: what runs while a threshold probes a criterion's expression.</summary>
public class BreakItP6ScorecardProbeTests(ITestOutputHelper output)
{
    private sealed class Applicant
    {
        public int Experience { get; set; }
        public bool HasDegree { get; set; }
        public bool IsVip { get; set; }
    }

    // The condition of OnlyWhen(Func<bool>) is read on every evaluation and on every ToExpression() call, so it also
    // runs inside the probe. There it asks a composite of ANOTHER scorecard's threshold about the manager.
    [Fact]
    public void A_Condition_Evaluated_While_A_Threshold_Probes_Should_Get_The_Same_Answer_As_Outside()
    {
        Scorecard<Applicant> seniority = Scorecard.For<Applicant>().Add(a => a.Experience >= 5, 10, "Experienced");
        ISpecification<Applicant> seniorGraduate = seniority.AtLeast(10).And(Spec.Where<Applicant>(a => a.HasDegree));
        Applicant manager = new() { Experience = 9, HasDegree = true };
        List<bool> answers = [];

        Scorecard<Applicant> scorecard = Scorecard.For<Applicant>().Add(a => a.Experience >= 1, 10, "Some experience");
        scorecard.Add(Spec.Where<Applicant>(a => a.HasDegree).OnlyWhen(() =>
        {
            bool answer = seniorGraduate.IsSatisfiedBy(manager);
            answers.Add(answer);
            return answer;
        }), 5, "Degree, when the manager is a senior graduate");
        ISpecification<Applicant> qualified = scorecard.AtLeast(15);

        qualified.IsSatisfiedBy(new Applicant { Experience = 2, HasDegree = true }).ShouldBeTrue();

        output.WriteLine("seniorGraduate.IsSatisfiedBy(manager) answered: " + string.Join(", ", answers));
        answers.ShouldAllBe(answer => answer);
    }

    [Fact]
    public void Threshold_Should_Agree_With_Its_Expression_When_A_Conditional_Bonus_Asks_Another_Threshold()
    {
        Scorecard<Applicant> seniority = Scorecard.For<Applicant>().Add(a => a.Experience >= 5, 10, "Experienced");
        ISpecification<Applicant> seniorGraduate = seniority.AtLeast(10).And(Spec.Where<Applicant>(a => a.HasDegree));
        Applicant manager = new() { Experience = 9, HasDegree = true };

        Scorecard<Applicant> scorecard = Scorecard.For<Applicant>().Add(a => a.Experience >= 5, 10, "Experienced");
        ISpecification<Applicant> qualified = scorecard.AtLeast(15);
        ISpecification<Applicant> vip = Spec.Where<Applicant>(a => a.IsVip);
        scorecard.Add(vip.Or(qualified).OnlyWhen(() => seniorGraduate.IsSatisfiedBy(manager)), 5, "VIP or already qualified, when the manager is a senior graduate");

        Applicant applicant = new() { Experience = 7, IsVip = true };

        bool inMemory = qualified.IsSatisfiedBy(applicant);
        bool byExpression = new[] { applicant }.AsQueryable().Any(qualified.ToExpression());
        output.WriteLine($"IsSatisfiedBy {inMemory}, expression {byExpression}");

        byExpression.ShouldBe(inMemory);
    }

    // The same bonus with a condition that asks an ordinary specification: both paths leave it out.
    [Fact]
    public void Control_Threshold_Agrees_With_Its_Expression_When_The_Condition_Asks_An_Ordinary_Specification()
    {
        ISpecification<Applicant> graduate = Spec.Where<Applicant>(a => a.HasDegree);
        Applicant manager = new() { Experience = 9, HasDegree = true };

        Scorecard<Applicant> scorecard = Scorecard.For<Applicant>().Add(a => a.Experience >= 5, 10, "Experienced");
        ISpecification<Applicant> qualified = scorecard.AtLeast(15);
        ISpecification<Applicant> vip = Spec.Where<Applicant>(a => a.IsVip);
        scorecard.Add(vip.Or(qualified).OnlyWhen(() => graduate.IsSatisfiedBy(manager)), 5, "VIP or already qualified, when the manager is a graduate");

        Applicant applicant = new() { Experience = 7, IsVip = true };

        bool inMemory = qualified.IsSatisfiedBy(applicant);
        bool byExpression = new[] { applicant }.AsQueryable().Any(qualified.ToExpression());
        output.WriteLine($"IsSatisfiedBy {inMemory}, expression {byExpression}");

        byExpression.ShouldBe(inMemory);
    }

    // Two thresholds made by the same call on the same scorecard.

    // ---- folds whose operands each pass a query as a value ----
    private sealed class Row
    {
        public int Id { get; set; }
    }

}
