using Shouldly;

namespace Masterly.Specification.UnitTests;

public class BreakItP3FixCoverageDeepTreeTests
{
    private sealed class Row
    {
        public int Id { get; set; }
    }

    private sealed class EitherSpecification(ISpecification<Row> left, ISpecification<Row> right)
        : OrSpecification<Row>(left, right);

    [Fact]
    public void ToTree_Should_Keep_A_User_Defined_Junction_On_The_Left_Spine_As_A_Named_Node()
    {
        ISpecification<Row> inner = new EitherSpecification(Spec.Where<Row>(r => r.Id == 1), Spec.Where<Row>(r => r.Id == 2));
        ISpecification<Row> spec = new EitherSpecification(inner, Spec.Where<Row>(r => r.Id == 3));

        SpecificationNode tree = spec.ToTree();

        tree.Name.ShouldBe("EitherSpecification");
        tree.Children.Count.ShouldBe(2);
        tree.Children[0].Name.ShouldBe("EitherSpecification");
        tree.Children[0].Children.Count.ShouldBe(2);
    }
}
