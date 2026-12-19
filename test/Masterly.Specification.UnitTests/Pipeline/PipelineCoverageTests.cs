using Shouldly;

namespace Masterly.Specification.UnitTests;

public class PipelineCoverageTests
{
    private sealed record Account(string Name, bool IsBusiness, decimal Balance, bool Verified);

    private static readonly Account Personal = new("Personal", false, 50m, true);
    private static readonly Account Business = new("Business", true, 5000m, false);
    private static readonly Account Poor = new("Poor", true, 10m, true);

    private static readonly ISpecification<Account> Rich = Spec.Where<Account>(a => a.Balance >= 1000m);
    private static readonly ISpecification<Account> Verified = Spec.Where<Account>(a => a.Verified);

    [Fact]
    public void AndThen_Should_Not_Build_The_Second_Specification_When_The_First_Fails()
    {
        int built = 0;
        ISpecification<Account> spec = Verified.AndThen(() =>
        {
            built++;
            return Rich;
        });

        spec.IsSatisfiedBy(Business).ShouldBeFalse();
        built.ShouldBe(0);

        spec.IsSatisfiedBy(Personal).ShouldBeFalse();
        built.ShouldBe(1);

        spec.IsSatisfiedBy(Personal with { Balance = 2000m }).ShouldBeTrue();
        built.ShouldBe(2);
    }

    [Fact]
    public void OrElse_Should_Not_Build_The_Second_Specification_When_The_First_Passes()
    {
        int built = 0;
        ISpecification<Account> spec = Verified.OrElse(() =>
        {
            built++;
            return Rich;
        });

        spec.IsSatisfiedBy(Personal).ShouldBeTrue();
        built.ShouldBe(0);

        spec.IsSatisfiedBy(Business).ShouldBeTrue();
        built.ShouldBe(1);

        spec.IsSatisfiedBy(Business with { Balance = 1m }).ShouldBeFalse();
        built.ShouldBe(2);
    }

    [Fact]
    public void AndThen_And_OrElse_Should_Agree_With_Their_Expressions()
    {
        ISpecification<Account> both = Verified.AndThen(() => Rich);
        ISpecification<Account> either = Verified.OrElse(() => Rich);
        Account[] accounts = [Personal, Business, Poor, Personal with { Name = "Both", Balance = 2000m }];

        foreach (Account account in accounts)
        {
            both.IsSatisfiedBy(account).ShouldBe(both.ToExpression().Compile()(account));
            either.IsSatisfiedBy(account).ShouldBe(either.ToExpression().Compile()(account));
        }
    }

    [Fact]
    public void ConditionalSpecification_Should_Reject_Null_Arguments()
    {
        Should.Throw<ArgumentNullException>(() => new ConditionalSpecification<Account>(null!, Rich)).ParamName.ShouldBe("condition");
        Should.Throw<ArgumentNullException>(() => new ConditionalSpecification<Account>(a => a.IsBusiness, null!)).ParamName.ShouldBe("whenTrue");
    }

    [Fact]
    public void ConditionalSpecification_Should_Pass_When_The_Condition_Is_False_And_No_Alternative_Is_Given()
    {
        ConditionalSpecification<Account> spec = new(a => a.IsBusiness, Rich);

        spec.IsSatisfiedBy(Personal).ShouldBeTrue();
        spec.IsSatisfiedBy(Business).ShouldBeTrue();
        spec.IsSatisfiedBy(Poor).ShouldBeFalse();
        new[] { Personal, Business, Poor }.AsQueryable().Where(spec.ToExpression()).Select(a => a.Name)
            .ShouldBe(["Personal", "Business"]);
    }

    [Fact]
    public void ConditionalSpecification_Should_Apply_The_Alternative_When_The_Condition_Is_False()
    {
        ConditionalSpecification<Account> spec = new(a => a.IsBusiness, Rich, Verified);

        spec.IsSatisfiedBy(Personal).ShouldBeTrue();
        spec.IsSatisfiedBy(Personal with { Verified = false }).ShouldBeFalse();
        spec.IsSatisfiedBy(Business).ShouldBeTrue();
        spec.IsSatisfiedBy(Poor).ShouldBeFalse();
    }

    [Fact]
    public void When_Without_A_Base_Should_Return_The_Conditional_Alone()
    {
        ISpecification<Account> spec = PipelineExtensions.When<Account>(a => a.IsBusiness, Rich).Otherwise(Verified);

        spec.ShouldBeOfType<ConditionalSpecification<Account>>();
        spec.IsSatisfiedBy(Business).ShouldBeTrue();
        spec.IsSatisfiedBy(Personal).ShouldBeTrue();
        spec.IsSatisfiedBy(Poor).ShouldBeFalse();
    }

    [Fact]
    public void When_With_A_Base_Should_Combine_It_With_The_Conditional()
    {
        ISpecification<Account> spec = Verified.When(a => a.IsBusiness, Rich).OtherwisePass();

        spec.ShouldBeOfType<AndSpecification<Account>>();
        spec.IsSatisfiedBy(Personal).ShouldBeTrue();
        spec.IsSatisfiedBy(Business).ShouldBeFalse();
        spec.IsSatisfiedBy(Poor).ShouldBeFalse();
        spec.IsSatisfiedBy(Poor with { Balance = 2000m }).ShouldBeTrue();
    }

    [Fact]
    public void Otherwise_Should_Reject_A_Null_Specification()
    {
        Should.Throw<ArgumentNullException>(() => PipelineExtensions.When<Account>(a => a.IsBusiness, Rich).Otherwise(null!))
            .ParamName.ShouldBe("specification");
    }

    [Fact]
    public void ConditionalSpecification_Should_Keep_Parameters_Of_Nested_Lambdas()
    {
        ISpecification<string> hasDigit = Spec.Where<string>(s => s.Any(c => char.IsDigit(c)));
        ISpecification<string> allUpper = Spec.Where<string>(s => s.All(c => char.IsUpper(c)));
        ConditionalSpecification<string> spec = new(s => s.Length > 3, hasDigit, allUpper);

        string[] values = ["AB", "ab", "abcd", "abc1"];

        values.AsQueryable().Where(spec.ToExpression()).ShouldBe(["AB", "abc1"]);
        values.Where(spec.IsSatisfiedBy).ShouldBe(["AB", "abc1"]);
    }
}
