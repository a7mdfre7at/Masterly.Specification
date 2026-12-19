using Shouldly;

namespace Masterly.Specification.UnitTests;

public class SpecificationEqualityComparerCoverageTests
{
    private sealed record Item(string Name, int Age);

    private static readonly SpecificationEqualityComparer<Item> Comparer = SpecificationEqualityComparer<Item>.Instance;

    [Fact]
    public void Equals_Should_Handle_Null_Specifications()
    {
        ISpecification<Item> spec = Spec.Where<Item>(i => i.Age > 1);

        Comparer.Equals(null, null).ShouldBeTrue();
        Comparer.Equals(spec, null).ShouldBeFalse();
        Comparer.Equals(null, spec).ShouldBeFalse();
        spec.IsStructurallyEqualTo(null).ShouldBeFalse();
    }

    [Fact]
    public void GetHashCode_Should_Be_Zero_For_A_Null_Specification()
    {
        Comparer.GetHashCode(null).ShouldBe(0);
    }

    [Fact]
    public void GetHashCode_Should_Agree_For_Equal_Specifications_With_Method_Calls()
    {
        string prefix = "A";
        ISpecification<Item> first = Spec.Where<Item>(i => i.Name.StartsWith(prefix) && i.Age > 1);
        ISpecification<Item> second = Spec.Where<Item>(x => x.Name.StartsWith("A") && x.Age > 1);
        ISpecification<Item> other = Spec.Where<Item>(x => x.Name.EndsWith("A") && x.Age > 1);

        Comparer.Equals(first, second).ShouldBeTrue();
        Comparer.GetHashCode(first).ShouldBe(Comparer.GetHashCode(second));
        new HashSet<ISpecification<Item>>([first, second, other], Comparer).Count.ShouldBe(2);
    }

    [Fact]
    public void IsStructurallyEqualTo_Should_Reject_A_Null_Specification_Argument()
    {
        ISpecification<Item> spec = null!;

        Should.Throw<ArgumentNullException>(() => spec.IsStructurallyEqualTo(Spec.Any<Item>())).ParamName.ShouldBe("specification");
        Should.Throw<ArgumentNullException>(() => spec.Simplify()).ParamName.ShouldBe("specification");
    }
}
