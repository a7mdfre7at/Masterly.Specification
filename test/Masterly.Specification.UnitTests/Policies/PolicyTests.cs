using System.Linq.Expressions;
using Shouldly;

namespace Masterly.Specification.UnitTests;

public class PolicyTests
{
    private record Applicant(string Name, int Age, decimal Income, bool HasDefaulted, string Country, bool IsEmployee = false);

    private class AdultSpecification : Specification<Applicant>
    {
        public override Expression<Func<Applicant, bool>> ToExpression() => a => a.Age >= 18;
    }

    private static readonly Applicant Good = new("Good", 35, 60000m, false, "JO");
    private static readonly Applicant YoungAndPoor = new("Young", 16, 500m, false, "JO");
    private static readonly Applicant Defaulter = new("Defaulter", 40, 90000m, true, "US");

    private static Policy<Applicant> LoanPolicy()
    {
        return Policy.For<Applicant>("Loan eligibility")
            .Require(new AdultSpecification().Named("Adult").WithMessage("Applicant must be an adult").WithCode("AGE-01"))
            .Require(a => a.Income >= 10000m, "Income must be at least 10,000", "INC-01")
            .Forbid(a => a.HasDefaulted, "Applicant has a previous default", "DEF-01")
            .Warn(a => a.Country == "JO", "Applicant is not a resident");
    }

    [Fact]
    public void Evaluate_Should_Report_No_Violations_For_A_Compliant_Object()
    {
        PolicyResult result = LoanPolicy().Evaluate(Good);

        result.IsSatisfied.ShouldBeTrue();
        result.Violations.ShouldBeEmpty();
        result.ToString().ShouldBe("Policy 'Loan eligibility' satisfied");
    }

    [Fact]
    public void Evaluate_Should_Report_Every_Broken_Rule_Not_Just_The_First()
    {
        PolicyResult result = LoanPolicy().Evaluate(YoungAndPoor);

        result.IsSatisfied.ShouldBeFalse();
        result.Violations.Select(v => v.Code).ShouldBe(["AGE-01", "INC-01"]);
        result.Violations[0].Message.ShouldBe("Applicant must be an adult");
        result.Violations[0].RuleName.ShouldBe("Adult");
        result.Violations[1].Message.ShouldBe("Income must be at least 10,000");
    }

    [Fact]
    public void Forbid_Should_Fail_When_The_Specification_Is_Satisfied()
    {
        PolicyResult result = LoanPolicy().Evaluate(Defaulter);

        result.Errors.Select(v => v.Code).ShouldBe(["DEF-01"]);
    }

    [Fact]
    public void Warnings_Should_Be_Reported_Without_Failing_The_Policy()
    {
        Applicant foreigner = new("Foreigner", 35, 60000m, false, "US");

        PolicyResult result = LoanPolicy().Evaluate(foreigner);

        result.IsSatisfied.ShouldBeTrue();
        result.Warnings.Single().Message.ShouldBe("Applicant is not a resident");
        result.Errors.ShouldBeEmpty();
        result.ToString().ShouldStartWith("Policy 'Loan eligibility' satisfied with warnings:");
    }

    [Fact]
    public void Rules_Without_A_Message_Should_Describe_Themselves()
    {
        Policy<Applicant> policy = Policy.For<Applicant>()
            .Require(a => a.Age >= 18)
            .Forbid(Spec.Where<Applicant>(a => a.HasDefaulted).Named("Defaulter"));

        PolicyResult result = policy.Evaluate(new Applicant("Bad", 10, 0m, true, "JO"));

        result.Violations.Select(v => v.Message).ShouldBe(
        [
            "Age >= 18 was not satisfied",
            "Defaulter must not be satisfied"
        ]);
    }

    [Fact]
    public void Rules_Should_Accept_Class_Typed_Specifications()
    {
        // Binds to the Specification<T> overload; without it this call would be ambiguous.
        Policy<Applicant> policy = Policy.For<Applicant>()
            .Require(new AdultSpecification(), "Must be an adult")
            .Forbid(new AdultSpecification() & Spec.Where<Applicant>(a => a.HasDefaulted), "Adult defaulter")
            .When(new AdultSpecification(), rules => rules.Require(a => a.Income > 0m, "Adults need an income"));

        policy.Evaluate(YoungAndPoor).Violations.Select(v => v.Message).ShouldBe(["Must be an adult"]);
        policy.Evaluate(Defaulter).Violations.Select(v => v.Message).ShouldBe(["Adult defaulter"]);
    }

    [Fact]
    public void When_Should_Apply_Rules_Only_To_Matching_Objects()
    {
        Policy<Applicant> policy = Policy.For<Applicant>()
            .Require(a => a.Age >= 18, "Must be an adult")
            .When(a => a.IsEmployee, rules => rules
                .Require(a => a.Income <= 50000m, "Staff loans are capped by income", "STAFF-01"));

        Applicant richEmployee = new("Staff", 30, 80000m, false, "JO", IsEmployee: true);
        Applicant richCustomer = new("Customer", 30, 80000m, false, "JO");

        policy.Evaluate(richEmployee).Violations.Single().Code.ShouldBe("STAFF-01");
        policy.Evaluate(richCustomer).IsSatisfied.ShouldBeTrue();
    }

    [Fact]
    public void Include_Should_Add_The_Rules_Of_Another_Policy()
    {
        Policy<Applicant> basics = Policy.For<Applicant>().Require(a => a.Age >= 18, "Must be an adult");
        Policy<Applicant> policy = Policy.For<Applicant>().Include(basics).Require(a => a.Income > 0m, "Needs an income");

        policy.Rules.Count.ShouldBe(2);
        policy.Evaluate(YoungAndPoor).Violations.Single().Message.ShouldBe("Must be an adult");
    }

    [Fact]
    public void IsSatisfiedBy_Should_Ignore_Warnings()
    {
        LoanPolicy().IsSatisfiedBy(new Applicant("Foreigner", 35, 60000m, false, "US")).ShouldBeTrue();
        LoanPolicy().IsSatisfiedBy(YoungAndPoor).ShouldBeFalse();
    }

    [Fact]
    public void EnsureSatisfiedBy_Should_Throw_With_The_Full_Result()
    {
        PolicyViolationException exception = Should.Throw<PolicyViolationException>(() => LoanPolicy().EnsureSatisfiedBy(YoungAndPoor));

        exception.Result.Violations.Count.ShouldBe(2);
        exception.Reasons.ShouldBe(["Applicant must be an adult", "Income must be at least 10,000"]);
        exception.Message.ShouldContain("[Error] AGE-01: Applicant must be an adult");

        Should.NotThrow(() => LoanPolicy().EnsureSatisfiedBy(Good));
    }

    [Fact]
    public void ToSpecification_Should_Filter_A_Query_By_The_Error_Rules()
    {
        IQueryable<Applicant> applicants = new[] { Good, YoungAndPoor, Defaulter, new("Foreigner", 35, 60000m, false, "US") }.AsQueryable();
        ISpecification<Applicant> eligible = LoanPolicy().ToSpecification();

        applicants.Where(eligible.ToExpression()).Select(a => a.Name).ShouldBe(["Good", "Foreigner"]);

        foreach (Applicant applicant in applicants)
            eligible.IsSatisfiedBy(applicant).ShouldBe(LoanPolicy().IsSatisfiedBy(applicant));
    }

    [Fact]
    public void ToSpecification_Of_An_Empty_Policy_Should_Match_Everything()
    {
        Policy.For<Applicant>().ToSpecification().IsSatisfiedBy(YoungAndPoor).ShouldBeTrue();
        Policy.For<Applicant>().Evaluate(YoungAndPoor).IsSatisfied.ShouldBeTrue();
    }

    [Fact]
    public void Specification_EnsureSatisfiedBy_Should_Explain_The_Failure()
    {
        ISpecification<Applicant> spec = new AdultSpecification().And(Spec.Where<Applicant>(a => a.Income >= 10000m));

        SpecificationNotSatisfiedException exception = Should.Throw<SpecificationNotSatisfiedException>(
            () => spec.EnsureSatisfiedBy(YoungAndPoor, "Applicant rejected"));

        exception.Reasons.ShouldBe(
        [
            "AdultSpecification: Age >= 18 was not satisfied (Age = 16)",
            "Income >= 10000 was not satisfied (Income = 500)"
        ]);
        exception.Message.ShouldStartWith("Applicant rejected: AdultSpecification: Age >= 18 was not satisfied");

        Should.NotThrow(() => spec.EnsureSatisfiedBy(Good));
    }
}
