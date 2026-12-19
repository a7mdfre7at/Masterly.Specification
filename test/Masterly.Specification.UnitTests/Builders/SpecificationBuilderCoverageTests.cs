using Shouldly;

namespace Masterly.Specification.UnitTests;

public class SpecificationBuilderCoverageTests
{
    private sealed record Product(string Name, decimal Price, bool Active, string Category);

    private static readonly Product[] Products =
    [
        new("Pen", 2m, true, "Office"),
        new("Desk", 300m, true, "Furniture"),
        new("Chair", 150m, false, "Furniture"),
        new("Lamp", 40m, false, "Office")
    ];

    private static string[] Names(ISpecification<Product> spec)
    {
        string[] queried = Products.AsQueryable().Where(spec.ToExpression()).Select(p => p.Name).ToArray();
        Products.Where(spec.IsSatisfiedBy).Select(p => p.Name).ToArray().ShouldBe(queried);
        return queried;
    }

    [Fact]
    public void Where_Called_Twice_Should_Combine_Both_Predicates_With_And()
    {
        ISpecification<Product> spec = Spec.For<Product>()
            .Where(p => p.Active)
            .Where(p => p.Price > 10m)
            .Build();

        spec.ShouldBeOfType<AndSpecification<Product>>();
        Names(spec).ShouldBe(["Desk"]);
    }

    [Fact]
    public void Group_On_An_Empty_Builder_Should_Start_With_The_Group()
    {
        ISpecification<Product> spec = Spec.For<Product>()
            .Group(g => g.Where(p => p.Category == "Office").Or(p => p.Price > 200m))
            .And(p => p.Active)
            .Build();

        Names(spec).ShouldBe(["Pen", "Desk"]);
    }

    [Fact]
    public void OrGroup_Should_Add_The_Group_As_An_Alternative()
    {
        ISpecification<Product> spec = Spec.For<Product>()
            .Where(p => p.Active)
            .OrGroup(g => g.Where(p => p.Category == "Furniture").And(p => p.Price < 200m))
            .Build();

        spec.ShouldBeOfType<OrSpecification<Product>>();
        Names(spec).ShouldBe(["Pen", "Desk", "Chair"]);
    }

    [Fact]
    public void OrGroup_With_An_Empty_Group_Should_Match_Everything()
    {
        ISpecification<Product> spec = Spec.For<Product>().Where(p => p.Active).OrGroup(g => g).Build();

        Names(spec).ShouldBe(["Pen", "Desk", "Chair", "Lamp"]);
    }

    [Fact]
    public void OrGroup_Should_Throw_When_The_Builder_Was_Not_Started()
    {
        Should.Throw<InvalidOperationException>(() => Spec.For<Product>().OrGroup(g => g.Where(p => p.Active)))
            .Message.ShouldBe("Specification not started. Call Where() first.");
    }

    [Fact]
    public void Combinators_Should_Throw_When_The_Builder_Was_Not_Started()
    {
        ISpecification<Product> active = Spec.Where<Product>(p => p.Active);

        Should.Throw<InvalidOperationException>(() => Spec.For<Product>().And(p => p.Active));
        Should.Throw<InvalidOperationException>(() => Spec.For<Product>().And(active));
        Should.Throw<InvalidOperationException>(() => Spec.For<Product>().Or(p => p.Active));
        Should.Throw<InvalidOperationException>(() => Spec.For<Product>().Or(active));
        Should.Throw<InvalidOperationException>(() => Spec.For<Product>().AndNot(p => p.Active));
        Should.Throw<InvalidOperationException>(() => Spec.For<Product>().AndNot(active));
        Should.Throw<InvalidOperationException>(() => Spec.For<Product>().Xor(p => p.Active));
        Should.Throw<InvalidOperationException>(() => Spec.For<Product>().Xor(active));
        Should.Throw<InvalidOperationException>(() => Spec.For<Product>().Not());
    }

    [Fact]
    public void Implicit_Conversion_Should_Produce_A_Specification_With_The_Built_Expression()
    {
        Specification<Product> spec = Spec.For<Product>().Where(p => p.Active).AndNot(p => p.Category == "Office");

        spec.ShouldBeOfType<ExpressionSpecification<Product>>();
        Names(spec).ShouldBe(["Desk"]);
    }

    [Fact]
    public void Implicit_Conversion_Of_An_Empty_Builder_Should_Match_Everything()
    {
        Specification<Product> spec = Spec.For<Product>();

        Names(spec).ShouldBe(["Pen", "Desk", "Chair", "Lamp"]);
    }
}
