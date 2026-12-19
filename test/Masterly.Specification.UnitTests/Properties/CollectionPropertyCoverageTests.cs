using Shouldly;

namespace Masterly.Specification.UnitTests;

public class CollectionPropertyCoverageTests
{
    private sealed record Order(string Name, IEnumerable<string>? Tags, List<int> Quantities);

    private static readonly Order Empty = new("Empty", [], []);
    private static readonly Order Single = new("Single", ["gift"], [5]);
    private static readonly Order Pair = new("Pair", ["gift", "express"], [1, 2]);
    private static readonly Order Triple = new("Triple", ["bulk", "express", "fragile"], [10, 20, 30]);
    private static readonly Order NoTags = new("NoTags", null, [3]);

    private static readonly Order[] WithTags = [Empty, Single, Pair, Triple];

    private static PropertySpecification<Order, IEnumerable<string>> Tags => Property<Order>.For<IEnumerable<string>>(o => o.Tags!);

    private static PropertySpecification<Order, IEnumerable<int>> Quantities => Property<Order>.For<IEnumerable<int>>(o => o.Quantities);

    // Runs the specification through both paths and checks they agree.
    private static string[] Names(ISpecification<Order> spec, IEnumerable<Order>? source = null)
    {
        Order[] orders = (source ?? WithTags).ToArray();
        string[] queried = orders.AsQueryable().Where(spec.ToExpression()).Select(o => o.Name).ToArray();
        string[] inMemory = orders.Where(spec.IsSatisfiedBy).Select(o => o.Name).ToArray();
        inMemory.ShouldBe(queried);
        return queried;
    }

    [Fact]
    public void Contains_Should_Match_Collections_Holding_The_Value()
    {
        Names(Tags.Contains("express")).ShouldBe(["Pair", "Triple"]);
        Names(Tags.Contains("missing")).ShouldBeEmpty();
        Names(Quantities.Contains(5)).ShouldBe(["Single"]);
    }

    [Fact]
    public void Contains_Should_Accept_A_Null_Element()
    {
        Order withNull = new("WithNull", ["a", null!], [1]);

        Names(Tags.Contains(null!), [Single, withNull]).ShouldBe(["WithNull"]);
    }

    [Fact]
    public void Contains_Should_Build_An_Enumerable_Contains_Call()
    {
        Tags.Contains("gift").ToExpression().ToString().ShouldBe("o => o.Tags.Contains(\"gift\")");
    }

    [Fact]
    public void IsEmpty_And_IsNotEmpty_Should_Split_The_Collections()
    {
        Names(Tags.IsEmpty()).ShouldBe(["Empty"]);
        Names(Tags.IsNotEmpty()).ShouldBe(["Single", "Pair", "Triple"]);
        Names(Quantities.IsEmpty()).ShouldBe(["Empty"]);
    }

    [Fact]
    public void IsEmpty_Should_Negate_An_Any_Call()
    {
        Tags.IsEmpty().ToExpression().ToString().ShouldBe("o => Not(o.Tags.Any())");
    }

    [Fact]
    public void HasCount_Should_Match_The_Exact_Count()
    {
        Names(Tags.HasCount(0)).ShouldBe(["Empty"]);
        Names(Tags.HasCount(2)).ShouldBe(["Pair"]);
        Names(Quantities.HasCount(3)).ShouldBe(["Triple"]);
        Names(Tags.HasCount(4)).ShouldBeEmpty();
    }

    [Fact]
    public void HasMinCount_Should_Include_The_Boundary()
    {
        Names(Tags.HasMinCount(2)).ShouldBe(["Pair", "Triple"]);
        Names(Quantities.HasMinCount(0)).ShouldBe(["Empty", "Single", "Pair", "Triple"]);
        Names(Tags.HasMinCount(4)).ShouldBeEmpty();
    }

    [Fact]
    public void HasMaxCount_Should_Include_The_Boundary()
    {
        Names(Tags.HasMaxCount(1)).ShouldBe(["Empty", "Single"]);
        Names(Quantities.HasMaxCount(0)).ShouldBe(["Empty"]);
        Names(Tags.HasMaxCount(3)).ShouldBe(["Empty", "Single", "Pair", "Triple"]);
    }

    [Fact]
    public void Count_Methods_Should_Compare_Enumerable_Count()
    {
        Tags.HasCount(2).ToExpression().ToString().ShouldBe("o => (o.Tags.Count() == 2)");
        Tags.HasMinCount(2).ToExpression().ToString().ShouldBe("o => (o.Tags.Count() >= 2)");
        Tags.HasMaxCount(2).ToExpression().ToString().ShouldBe("o => (o.Tags.Count() <= 2)");
    }

    [Fact]
    public void Any_Should_Match_When_Some_Element_Satisfies_The_Predicate()
    {
        Names(Tags.Any(t => t.StartsWith("ex"))).ShouldBe(["Pair", "Triple"]);
        Names(Quantities.Any(q => q > 15)).ShouldBe(["Triple"]);
        Names(Quantities.Any(q => q > 100)).ShouldBeEmpty();
    }

    [Fact]
    public void All_Should_Match_When_Every_Element_Satisfies_The_Predicate()
    {
        // An empty collection satisfies All vacuously.
        Names(Quantities.All(q => q >= 5)).ShouldBe(["Empty", "Single", "Triple"]);
        Names(Tags.All(t => t.Length == 4)).ShouldBe(["Empty", "Single"]);
    }

    [Fact]
    public void Any_And_All_Should_Embed_The_Element_Predicate()
    {
        Quantities.Any(q => q > 1).ToExpression().ToString().ShouldBe("o => o.Quantities.Any(q => (q > 1))");
        Quantities.All(q => q > 1).ToExpression().ToString().ShouldBe("o => o.Quantities.All(q => (q > 1))");
    }

    [Fact]
    public void Collection_Specifications_Should_Compose_With_Other_Specifications()
    {
        ISpecification<Order> spec = Tags.HasMinCount(2).And(Quantities.Any(q => q >= 10));

        Names(spec).ShouldBe(["Triple"]);
    }

    [Fact]
    public void Collection_Specifications_Should_Throw_For_A_Null_Collection()
    {
        // The builders do not guard against a null collection: the LINQ operator receives it as its source.
        ISpecification<Order>[] specs =
        [
            Tags.Contains("gift"), Tags.IsEmpty(), Tags.IsNotEmpty(), Tags.HasCount(0), Tags.HasMinCount(0),
            Tags.HasMaxCount(0), Tags.Any(t => t == "gift"), Tags.All(t => t == "gift")
        ];

        foreach (ISpecification<Order> spec in specs)
        {
            Should.Throw<ArgumentNullException>(() => spec.IsSatisfiedBy(NoTags)).ParamName.ShouldBe("source");
            Should.Throw<ArgumentNullException>(() => new[] { NoTags }.AsQueryable().Where(spec.ToExpression()).ToList())
                .ParamName.ShouldBe("source");
        }
    }

    [Fact]
    public void Collection_Specifications_Should_Handle_A_Null_Collection_When_Guarded_By_IsNotNull()
    {
        ISpecification<Order> spec = Tags.IsNotNull().And(Tags.Contains("gift"));
        ISpecification<Order> emptyOrMissing = Tags.IsNull().Or(Tags.IsEmpty());

        Names(spec, [NoTags, Single, Triple]).ShouldBe(["Single"]);
        Names(emptyOrMissing, [NoTags, Empty, Single]).ShouldBe(["NoTags", "Empty"]);
    }

    [Fact]
    public void Collection_Methods_Should_Reject_A_Null_Property()
    {
        PropertySpecification<Order, IEnumerable<string>> property = null!;

        Should.Throw<ArgumentNullException>(() => property.Contains("x")).ParamName.ShouldBe("property");
        Should.Throw<ArgumentNullException>(() => property.IsEmpty()).ParamName.ShouldBe("property");
        Should.Throw<ArgumentNullException>(() => property.IsNotEmpty()).ParamName.ShouldBe("property");
        Should.Throw<ArgumentNullException>(() => property.HasCount(1)).ParamName.ShouldBe("property");
        Should.Throw<ArgumentNullException>(() => property.HasMinCount(1)).ParamName.ShouldBe("property");
        Should.Throw<ArgumentNullException>(() => property.HasMaxCount(1)).ParamName.ShouldBe("property");
        Should.Throw<ArgumentNullException>(() => property.Any(t => true)).ParamName.ShouldBe("property");
        Should.Throw<ArgumentNullException>(() => property.All(t => true)).ParamName.ShouldBe("property");
    }

    [Fact]
    public void Collection_Specifications_Should_Read_The_Collection_At_Evaluation_Time()
    {
        List<int> quantities = [1];
        Order order = new("Live", null, quantities);
        ISpecification<Order> spec = Quantities.HasCount(2);

        spec.IsSatisfiedBy(order).ShouldBeFalse();
        quantities.Add(2);
        spec.IsSatisfiedBy(order).ShouldBeTrue();
    }
}
