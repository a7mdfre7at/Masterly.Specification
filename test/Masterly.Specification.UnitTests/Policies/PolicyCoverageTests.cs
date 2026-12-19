using Shouldly;

namespace Masterly.Specification.UnitTests;

public class PolicyCoverageTests
{
    private sealed record Applicant(int Age, decimal Income, bool Banned, string? Phone);

    // Typed as the interface so that the ISpecification<T> overloads are the ones selected.
    private static readonly ISpecification<Applicant> Adult = Spec.Where<Applicant>(a => a.Age >= 18).Named("Adult");
    private static readonly ISpecification<Applicant> Banned = Spec.Where<Applicant>(a => a.Banned).Named("Banned");
    private static readonly ISpecification<Applicant> WellPaid = Spec.Where<Applicant>(a => a.Income >= 1000m).Named("WellPaid");
    private static readonly ISpecification<Applicant> HasPhone = Spec.Where<Applicant>(a => a.Phone != null).Named("HasPhone");

    private static readonly Applicant Ideal = new(30, 5000m, false, "555");
    private static readonly Applicant Minor = new(16, 0m, false, null);
    private static readonly Applicant Blocked = new(40, 100m, true, "555");

    [Fact]
    public void Interface_Overloads_Should_Add_Rules_Of_Every_Severity()
    {
        Policy<Applicant> policy = Policy.For<Applicant>("Loan")
            .Require(Adult, code: "AGE")
            .Forbid(Banned, "Applicant is banned")
            .Warn(WellPaid)
            .Inform(HasPhone, code: "PHONE");

        policy.Rules.Select(r => r.Severity).ShouldBe([RuleSeverity.Error, RuleSeverity.Error, RuleSeverity.Warning, RuleSeverity.Info]);
        policy.Rules.Select(r => r.Message).ShouldBe(
            ["Adult was not satisfied", "Applicant is banned", "WellPaid was not satisfied", "HasPhone was not satisfied"]);
        policy.Rules.Select(r => r.Code).ShouldBe(["AGE", null, null, "PHONE"]);

        policy.IsSatisfiedBy(Ideal).ShouldBeTrue();
        policy.IsSatisfiedBy(Blocked).ShouldBeFalse();

        PolicyResult minor = policy.Evaluate(Minor);
        minor.Errors.Select(v => v.Code).ShouldBe(["AGE"]);
        minor.Warnings.Select(v => v.RuleName).ShouldBe(["WellPaid"]);
        minor.Notices.Select(v => v.Code).ShouldBe(["PHONE"]);
    }

    [Fact]
    public void Class_Typed_Overloads_Of_Warn_And_Inform_Should_Not_Fail_The_Policy()
    {
        Specification<Applicant> wellPaid = Spec.Where<Applicant>(a => a.Income >= 1000m).AsSpecification();
        Specification<Applicant> hasPhone = Spec.Where<Applicant>(a => a.Phone != null).AsSpecification();

        Policy<Applicant> policy = Policy.For<Applicant>()
            .Warn(wellPaid, "Low income", "INCOME")
            .Inform(hasPhone, "No phone");

        PolicyResult result = policy.Evaluate(Minor);

        result.IsSatisfied.ShouldBeTrue();
        result.Warnings.Single().Message.ShouldBe("Low income");
        result.Notices.Single().Message.ShouldBe("No phone");
        policy.IsSatisfiedBy(Minor).ShouldBeTrue();
        policy.ToSpecification().ShouldBeOfType<AnySpecification<Applicant>>();
    }

    [Fact]
    public void Forbid_With_An_Interface_Should_Fail_Objects_That_Match()
    {
        Policy<Applicant> policy = Policy.For<Applicant>().Forbid(Banned);

        policy.Evaluate(Blocked).Errors.Single().Message.ShouldBe("Banned must not be satisfied");
        policy.IsSatisfiedBy(Ideal).ShouldBeTrue();
        new[] { Ideal, Blocked }.AsQueryable().Where(policy.ToSpecification().ToExpression()).ShouldBe([Ideal]);
    }

    [Fact]
    public void Result_Of_An_Unnamed_Policy_Should_Be_Titled_Policy()
    {
        Policy<Applicant> policy = Policy.For<Applicant>().Require(Adult, "Must be an adult", "AGE").Warn(WellPaid, "Low income");

        policy.Evaluate(Ideal).ToString().ShouldBe("Policy satisfied");

        string expected = "Policy not satisfied:"
            + Environment.NewLine + "  - [Error] AGE: Must be an adult"
            + Environment.NewLine + "  - [Warning] Low income";
        policy.Evaluate(Minor).ToString().ShouldBe(expected);
        policy.Evaluate(Minor).ToString().ShouldBe(expected);
    }

    [Fact]
    public void EnsureSatisfiedBy_Should_Use_The_Custom_Message()
    {
        ISpecification<Applicant> adult = Spec.Where<Applicant>(a => a.Age >= 18);

        SpecificationNotSatisfiedException exception =
            Should.Throw<SpecificationNotSatisfiedException>(() => adult.EnsureSatisfiedBy(Minor, "Applicant rejected"));

        exception.Message.ShouldStartWith("Applicant rejected: ");
        exception.Message.ShouldEndWith(".");
        exception.Reasons.ShouldNotBeEmpty();
    }

    [Fact]
    public void EnsureSatisfiedBy_Should_End_The_Summary_When_The_Trace_Finds_No_Reason()
    {
        // The condition is read on every evaluation: the in-memory check applies the rule and fails,
        // the trace taken afterwards sees it switched off and passes, so there is no reason to list.
        int reads = 0;
        ISpecification<Applicant> spec = Spec.Where<Applicant>(a => a.Age >= 18).OnlyWhen(() => reads++ == 0);

        SpecificationNotSatisfiedException exception =
            Should.Throw<SpecificationNotSatisfiedException>(() => spec.EnsureSatisfiedBy(Minor));

        exception.Message.ShouldBe("The specification was not satisfied.");
        exception.Reasons.ShouldBeEmpty();
    }

    [Fact]
    public void EnsureSatisfiedBy_Should_Reject_A_Null_Specification()
    {
        Should.Throw<ArgumentNullException>(() => ((ISpecification<Applicant>)null!).EnsureSatisfiedBy(Ideal))
            .ParamName.ShouldBe("specification");
    }
}
