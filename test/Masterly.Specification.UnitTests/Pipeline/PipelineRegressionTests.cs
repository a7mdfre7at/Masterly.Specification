using Shouldly;

namespace Masterly.Specification.UnitTests;

public class PipelineRegressionTests
{
    private sealed record Invoice(decimal Amount);

    private static readonly Invoice Small = new(10);
    private static readonly Invoice Large = new(5000);

    [Fact]
    public void OnlyWhen_With_A_Delegate_Should_Read_The_Condition_At_Evaluation_Time()
    {
        bool enabled = false;
        int reads = 0;
        ISpecification<Invoice> highValue = Spec.Where<Invoice>(i => i.Amount > 1000);

        ISpecification<Invoice> spec = highValue.OnlyWhen(() => { reads++; return enabled; });

        reads.ShouldBe(0);
        spec.IsSatisfiedBy(Small).ShouldBeTrue();
        new[] { Small, Large }.AsQueryable().Where(spec.ToExpression()).Count().ShouldBe(2);

        enabled = true;

        spec.IsSatisfiedBy(Small).ShouldBeFalse();
        spec.IsSatisfiedBy(Large).ShouldBeTrue();
        new[] { Small, Large }.AsQueryable().Where(spec.ToExpression()).ShouldBe([Large]);
        reads.ShouldBe(5);
    }

    [Fact]
    public void SkipWhen_With_A_Delegate_Should_Read_The_Condition_At_Evaluation_Time()
    {
        bool skip = true;
        ISpecification<Invoice> spec = Spec.Where<Invoice>(i => i.Amount > 1000).SkipWhen(() => skip);

        spec.IsSatisfiedBy(Small).ShouldBeTrue();

        skip = false;

        spec.IsSatisfiedBy(Small).ShouldBeFalse();
        spec.IsSatisfiedBy(Large).ShouldBeTrue();
    }

    [Fact]
    public void Pipeline_Methods_Should_Reject_Null_Arguments()
    {
        ISpecification<Invoice> spec = Spec.Where<Invoice>(i => i.Amount > 0);

        Should.Throw<ArgumentNullException>(() => spec.OnlyWhen((Func<bool>)null!));
        Should.Throw<ArgumentNullException>(() => ((ISpecification<Invoice>)null!).OnlyWhen(true));
        Should.Throw<ArgumentNullException>(() => spec.OrElse(null!));
        Should.Throw<ArgumentNullException>(() => spec.AndThen(null!));
        Should.Throw<ArgumentNullException>(() => spec.Chain(null!));
        Should.Throw<ArgumentNullException>(() => spec.When(i => true, spec).Otherwise(null!));
    }
}
