using System.Linq.Expressions;
using Shouldly;

namespace Masterly.Specification.UnitTests;

/// <summary>
/// break-it pass 7 fix (BI-7.5, BI-7.6, BI-7.7): a criterion whose tree is deep enough that looking for the thresholds
/// it holds continues on StackGuard's thread. Whether the criterion is left out is still decided with the scorecard
/// state of the thread evaluating it.
/// </summary>
public class BreakItP7FixCoverageScorecardDeepTests
{
    private const int Operands = 700;
    private const int SmallStack = 256 * 1024;

    private sealed class Applicant
    {
        public int Experience { get; set; }
        public Company? Company { get; set; }
        public Company? Other { get; set; }
    }

    private sealed class Company
    {
        public int Revenue { get; set; }
    }

    private static TResult OnSmallStack<TResult>(Func<TResult> action)
    {
        TResult result = default!;
        Exception? failure = null;
        Thread thread = new(() =>
        {
            try
            {
                result = action();
            }
            catch (Exception exception)
            {
                failure = exception;
            }
        }, SmallStack);

        thread.Start();
        thread.Join();
        failure.ShouldBeNull();
        return result;
    }

    // Experienced 10, and 5 for "always, or ... or not qualified", with the threshold at the bottom of a right-deep
    // chain. Evaluating the bonus stops at its first operand, so only the search of its tree finds the threshold.
    [Fact]
    public void A_Deep_Criterion_Holding_The_Threshold_Should_Be_Left_Out_On_Both_Paths_On_A_Small_Stack()
    {
        Scorecard<Applicant> scorecard = Scorecard.For<Applicant>().Add(a => a.Experience >= 5, 10, "Experienced");
        ISpecification<Applicant> qualified = scorecard.AtLeast(15);
        ISpecification<Applicant> always = Spec.Where<Applicant>(a => a.Experience != -1);
        ISpecification<Applicant> bonus = qualified.Not();
        for (int i = 0; i < Operands; i++)
            bonus = always.Or(bonus);
        scorecard.Add(bonus, 5, "Bonus");

        Applicant applicant = new() { Experience = 7 };

        OnSmallStack(() => qualified.IsSatisfiedBy(applicant)).ShouldBeFalse();
        OnSmallStack(() => new[] { applicant }.AsQueryable().Any(qualified.ToExpression())).ShouldBeFalse();
        OnSmallStack(() => scorecard.Score(applicant)).ShouldBe(15);
    }

    // A specification of another entity type asked about a value read from the row through a deep expression: the
    // search for the row's parameter in it continues on StackGuard's thread, and the criterion is guarded.
    [Fact]
    public void A_Criterion_Asking_Another_Entity_Type_About_A_Deep_Row_Value_Should_Agree_On_A_Small_Stack()
    {
        ISpecification<Company> goodCompany = Scorecard.For<Company>().Add(c => c.Revenue > 100, 10, "Revenue").AtLeast(10);
        ParameterExpression applicant = Expression.Parameter(typeof(Applicant), "a");
        Expression company = Expression.Property(applicant, nameof(Applicant.Company));
        for (int i = 0; i < Operands; i++)
            company = Expression.Coalesce(company, Expression.Property(applicant, nameof(Applicant.Other)));
        Expression<Func<Applicant, bool>> asksTheCompany = Expression.Lambda<Func<Applicant, bool>>(
            Expression.Call(Expression.Constant(goodCompany), typeof(ISpecification<Company>).GetMethod(nameof(ISpecification<Company>.IsSatisfiedBy))!, company),
            applicant);

        Scorecard<Applicant> scorecard = Scorecard.For<Applicant>().Add(a => a.Experience >= 5, 10, "Experienced").Add(asksTheCompany, 5, "Good company");
        ISpecification<Applicant> qualified = scorecard.AtLeast(15);
        Applicant person = new() { Experience = 7, Company = new Company { Revenue = 500 } };

        Expression<Func<Applicant, bool>> expression = OnSmallStack(qualified.ToExpression);
        expression.ToString().ShouldContain("Ask(");
        OnSmallStack(() => qualified.IsSatisfiedBy(person)).ShouldBeTrue();
        new[] { person }.AsQueryable().Any(expression).ShouldBeTrue();
    }
}
