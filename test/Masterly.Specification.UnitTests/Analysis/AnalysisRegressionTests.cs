using Shouldly;

namespace Masterly.Specification.UnitTests;

public class AnalysisRegressionTests
{
    private sealed record Item(int Value);

    [Fact]
    public void Logic_Extensions_Should_Name_The_Null_Argument()
    {
        ISpecification<Item> spec = Spec.Where<Item>(i => i.Value > 0);

        Should.Throw<ArgumentNullException>(() => spec.IsEquivalentTo(null!)).ParamName.ShouldBe("other");
        Should.Throw<ArgumentNullException>(() => spec.Entails(null!)).ParamName.ShouldBe("other");
        Should.Throw<ArgumentNullException>(() => ((ISpecification<Item>)null!).IsMutuallyExclusiveWith(spec)).ParamName.ShouldBe("specification");
        Should.Throw<ArgumentNullException>(() => ((ISpecification<Item>)null!).Analyze()).ParamName.ShouldBe("specification");
        Should.Throw<ArgumentNullException>(() => ((ISpecification<Item>)null!).Describe()).ParamName.ShouldBe("specification");
    }

    [Fact]
    public void Composite_Constructors_Should_Reject_Null_Parts()
    {
        ISpecification<Item> spec = Spec.Where<Item>(i => i.Value > 0);

        Should.Throw<ArgumentNullException>(() => new AndSpecification<Item>(spec, null!)).ParamName.ShouldBe("right");
        Should.Throw<ArgumentNullException>(() => new OrSpecification<Item>(null!, spec)).ParamName.ShouldBe("left");
        Should.Throw<ArgumentNullException>(() => new NotSpecification<Item>(null!)).ParamName.ShouldBe("specification");
    }
}
