using System.Linq.Expressions;
using Shouldly;

namespace Masterly.Specification.UnitTests;

public class SpecificationCoverageTests
{
    private sealed record Number(int Value);

    private sealed class Positive : Specification<Number>
    {
        public override Expression<Func<Number, bool>> ToExpression() => n => n.Value > 0;
    }

    private sealed class Even : Specification<Number>
    {
        public override Expression<Func<Number, bool>> ToExpression() => n => n.Value % 2 == 0;
    }

    private static readonly Number[] Numbers = [new(-2), new(-1), new(0), new(1), new(2)];

    private static int[] Values(ISpecification<Number> spec)
    {
        int[] queried = Numbers.AsQueryable().Where(spec.ToExpression()).Select(n => n.Value).ToArray();
        Numbers.Where(spec.IsSatisfiedBy).Select(n => n.Value).ToArray().ShouldBe(queried);
        return queried;
    }

    [Fact]
    public void Implicit_Conversion_Should_Return_The_Expression()
    {
        Positive positive = new();
        Expression<Func<Number, bool>> expression = positive;

        expression.ToString().ShouldBe("n => (n.Value > 0)");
        Numbers.AsQueryable().Where(expression).Select(n => n.Value).ShouldBe([1, 2]);
    }

    [Fact]
    public void Or_Operator_Should_Accept_An_Interface_On_Either_Side()
    {
        ISpecification<Number> even = new Even();

        Specification<Number> right = new Positive() | even;
        Specification<Number> left = even | new Positive();

        right.ShouldBeOfType<OrSpecification<Number>>();
        Values(right).ShouldBe([-2, 0, 1, 2]);
        Values(left).ShouldBe([-2, 0, 1, 2]);
    }

    [Fact]
    public void Xor_Operator_Should_Accept_An_Interface_On_Either_Side()
    {
        ISpecification<Number> even = new Even();

        Specification<Number> right = new Positive() ^ even;
        Specification<Number> left = even ^ new Positive();

        right.ShouldBeOfType<XorSpecification<Number>>();
        Values(right).ShouldBe([-2, 0, 1]);
        Values(left).ShouldBe([-2, 0, 1]);
    }

    [Fact]
    public void Mixed_Operators_Should_Reject_Null_Operands()
    {
        ISpecification<Number> missing = null!;
        Positive positive = new();

        Should.Throw<ArgumentNullException>(() => positive | missing).ParamName.ShouldBe("right");
        Should.Throw<ArgumentNullException>(() => missing | positive).ParamName.ShouldBe("left");
        Should.Throw<ArgumentNullException>(() => positive ^ missing).ParamName.ShouldBe("right");
        Should.Throw<ArgumentNullException>(() => missing ^ positive).ParamName.ShouldBe("left");
    }
}
