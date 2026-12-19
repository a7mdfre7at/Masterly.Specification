using Shouldly;

namespace Masterly.Specification.UnitTests;

/// <summary>
/// Clone() copies what the specification is, whatever type the variable has: a projected query held as its base class
/// used to come back without its projection.
/// </summary>
public class QuerySpecificationCloneTests
{
    private sealed record Product(int Id, string Name, string[] Tags);

    private static readonly Product[] Products = [new(1, "Laptop", ["a", "b"]), new(2, "Mouse", ["c"]), new(3, "Desk", [])];

    private sealed class NamesById : QuerySpecification<Product, string>
    {
        public NamesById()
        {
            Select(p => p.Name).OrderBy(p => p.Id);
        }
    }

    [Fact]
    public void Cloning_Through_The_Base_Type_Should_Keep_A_Select_Projection()
    {
        QuerySpecification<Product> query = Spec.Query<Product>().OrderByDescending(p => p.Id).Select(p => p.Name);

        QuerySpecification<Product, string> copy = query.Clone().ShouldBeOfType<QuerySpecification<Product, string>>();

        copy.Evaluate(Products).ShouldBe(["Desk", "Mouse", "Laptop"]);
        copy.Apply(Products.AsQueryable()).ShouldBe(["Desk", "Mouse", "Laptop"]);
    }

    [Fact]
    public void Cloning_Through_The_Base_Type_Should_Keep_A_SelectMany_Projection_And_Its_Post_Processor()
    {
        QuerySpecification<Product> query = Spec.Query<Product>().OrderBy(p => p.Id).SelectMany(p => p.Tags)
            .PostProcessResults(tags => tags.Select(t => t.ToUpperInvariant()));

        QuerySpecification<Product, string> copy = query.Clone().ShouldBeOfType<QuerySpecification<Product, string>>();

        copy.Evaluate(Products).ShouldBe(["A", "B", "C"]);
    }

    [Fact]
    public void Cloning_A_Derived_Projected_Query_Through_The_Base_Type_Should_Keep_The_Query()
    {
        QuerySpecification<Product> query = new NamesById();

        ((QuerySpecification<Product, string>)query.Clone()).Evaluate(Products).ShouldBe(["Laptop", "Mouse", "Desk"]);
    }

    [Fact]
    public void A_Copy_Made_Through_The_Base_Type_Should_Be_Independent()
    {
        QuerySpecification<Product, string> original = Spec.Query<Product>().OrderBy(p => p.Id).Select(p => p.Name);
        QuerySpecification<Product> asBase = original;

        QuerySpecification<Product> copy = asBase.Clone().Take(1).TagWith("copy");

        original.Evaluate(Products).Count().ShouldBe(3);
        original.Tags.ShouldBeEmpty();
        ((QuerySpecification<Product, string>)copy).Evaluate(Products).ShouldBe(["Laptop"]);
    }

    [Fact]
    public void Cloning_An_Unprojected_Query_Should_Return_An_Unprojected_One()
    {
        Spec.Query<Product>().Where(p => p.Id > 1).Clone().ShouldBeOfType<QuerySpecification<Product>>()
            .Evaluate(Products).Select(p => p.Id).ShouldBe([2, 3]);
        Spec.Query<Product>().Include(p => p.Tags).Clone().ShouldBeOfType<QuerySpecification<Product>>()
            .Includes.Count.ShouldBe(1);
    }
}
