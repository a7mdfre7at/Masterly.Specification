using Shouldly;

namespace Masterly.Specification.UnitTests;

public class CompositeCoverageTests
{
    private sealed record Item(string Name, int Price, bool InStock, string[] Tags);

    private static readonly Item[] Items =
    [
        new("A", 5, true, ["new"]),
        new("B", 50, true, []),
        new("C", 500, false, ["new", "sale"]),
        new("D", 50, false, ["sale"])
    ];

    private static readonly ISpecification<Item> Cheap = Spec.Where<Item>(i => i.Price < 100);
    private static readonly ISpecification<Item> InStock = Spec.Where<Item>(i => i.InStock);

    // A child whose expression contains a nested lambda with its own parameter.
    private static readonly ISpecification<Item> OnSale = Spec.Where<Item>(i => i.Tags.Any(t => t == "sale"));

    private static IEnumerable<ISpecification<Item>> Three => new List<ISpecification<Item>> { Cheap, InStock, OnSale };

    private static string[] Names(ISpecification<Item> spec)
    {
        string[] queried = Items.AsQueryable().Where(spec.ToExpression()).Select(i => i.Name).ToArray();
        Items.Where(spec.IsSatisfiedBy).Select(i => i.Name).ToArray().ShouldBe(queried);
        return queried;
    }

    [Fact]
    public void Sequence_Overloads_Should_Match_Their_Params_Counterparts()
    {
        Names(Specifications.All(Three)).ShouldBe(Names(Specifications.All(Cheap, InStock, OnSale)));
        Names(Specifications.All(Three)).ShouldBeEmpty();
        Names(Specifications.Exactly(2, Three)).ShouldBe(["A", "B", "D"]);
        Names(Specifications.AtLeast(2, Three)).ShouldBe(["A", "B", "D"]);
        Names(Specifications.AtMost(1, Three)).ShouldBe(["C"]);
        Names(Specifications.NoneOf(Three)).ShouldBeEmpty();
        Names(Specifications.NoneOf(new List<ISpecification<Item>> { InStock, OnSale })).ShouldBeEmpty();
        Names(Specifications.NoneOf(new List<ISpecification<Item>> { Cheap })).ShouldBe(["C"]);
    }

    [Fact]
    public void Cardinality_Specifications_Should_Count_Children_With_Nested_Lambdas()
    {
        // A: cheap+stock, B: cheap+stock, C: sale, D: cheap+sale
        Names(Specifications.Exactly(1, Three)).ShouldBe(["C"]);
        Names(Specifications.AtLeast(1, OnSale)).ShouldBe(["C", "D"]);
        Names(Specifications.AtMost(0, OnSale)).ShouldBe(["A", "B"]);
    }

    [Fact]
    public void Cardinality_Specifications_Should_Reject_An_Empty_List()
    {
        Should.Throw<ArgumentException>(() => Specifications.Exactly<Item>(0)).ParamName.ShouldBe("specifications");
        Should.Throw<ArgumentException>(() => Specifications.AtLeast<Item>(0)).ParamName.ShouldBe("specifications");
        Should.Throw<ArgumentException>(() => Specifications.AtMost<Item>(0)).ParamName.ShouldBe("specifications");
        Should.Throw<ArgumentException>(() => Specifications.AnyOf<Item>()).ParamName.ShouldBe("specifications");
        Should.Throw<ArgumentException>(() => Specifications.AnyOf(Enumerable.Empty<ISpecification<Item>>()))
            .ParamName.ShouldBe("specifications");
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(4)]
    public void Cardinality_Specifications_Should_Reject_A_Count_Outside_The_Range(int count)
    {
        Should.Throw<ArgumentOutOfRangeException>(() => Specifications.Exactly(count, Three)).ParamName.ShouldBe("count");
        Should.Throw<ArgumentOutOfRangeException>(() => Specifications.AtLeast(count, Three)).ParamName.ShouldBe("count");
        Should.Throw<ArgumentOutOfRangeException>(() => Specifications.AtMost(count, Three)).ParamName.ShouldBe("count");
    }

    [Fact]
    public void Cardinality_Specifications_Should_Accept_The_Boundary_Counts()
    {
        Specifications.Exactly(0, Three).ShouldBeOfType<ExactlySpecification<Item>>().Count.ShouldBe(0);
        Specifications.AtLeast(3, Three).ShouldBeOfType<AtLeastSpecification<Item>>().Count.ShouldBe(3);
        Specifications.AtMost(3, Three).ShouldBeOfType<AtMostSpecification<Item>>().Specifications.Count.ShouldBe(3);
        Names(Specifications.AtMost(3, Three)).ShouldBe(["A", "B", "C", "D"]);
    }

    [Fact]
    public void Composites_Should_Reject_A_Null_List()
    {
        Should.Throw<ArgumentNullException>(() => Specifications.All((IEnumerable<ISpecification<Item>>)null!)).ParamName.ShouldBe("specifications");
        Should.Throw<ArgumentNullException>(() => Specifications.AnyOf((IEnumerable<ISpecification<Item>>)null!)).ParamName.ShouldBe("specifications");
        Should.Throw<ArgumentNullException>(() => Specifications.Exactly(0, (IEnumerable<ISpecification<Item>>)null!)).ParamName.ShouldBe("specifications");
        Should.Throw<ArgumentNullException>(() => Specifications.AtLeast(0, (IEnumerable<ISpecification<Item>>)null!)).ParamName.ShouldBe("specifications");
        Should.Throw<ArgumentNullException>(() => Specifications.AtMost(0, (IEnumerable<ISpecification<Item>>)null!)).ParamName.ShouldBe("specifications");
    }
}
