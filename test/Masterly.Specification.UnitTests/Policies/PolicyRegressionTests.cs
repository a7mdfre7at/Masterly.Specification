using Shouldly;

namespace Masterly.Specification.UnitTests;

public class PolicyRegressionTests
{
    private sealed record Account(string Email, bool Verified, string? Phone);

    [Fact]
    public void Inform_Should_Report_Info_Violations_Without_Failing_The_Policy()
    {
        Policy<Account> policy = Policy.For<Account>("Signup")
            .Require(a => a.Email.Contains('@'), "Email is invalid", "EMAIL")
            .Warn(a => a.Verified, "Not verified")
            .Inform(a => a.Phone != null, "No phone number", "PHONE");

        PolicyResult withoutPhone = policy.Evaluate(new Account("a@b.c", true, null));

        withoutPhone.IsSatisfied.ShouldBeTrue();
        withoutPhone.Warnings.ShouldBeEmpty();
        withoutPhone.Notices.Single().Code.ShouldBe("PHONE");
        withoutPhone.Violations.Single().Severity.ShouldBe(RuleSeverity.Info);
        withoutPhone.ToString().ShouldContain("satisfied with notices");

        policy.IsSatisfiedBy(new Account("a@b.c", false, null)).ShouldBeTrue();
        policy.ToSpecification().IsSatisfiedBy(new Account("a@b.c", false, null)).ShouldBeTrue();
        policy.Evaluate(new Account("a@b.c", false, null)).ToString().ShouldContain("satisfied with warnings");
    }
}
