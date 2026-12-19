using Shouldly;

namespace Masterly.Specification.UnitTests;

public class PropertyRegressionTests
{
    private sealed record Product(string? Code, int Stock, int? Rating, Version Release, Grade Grade);

    // A value type that implements IComparable<T> explicitly and defines no comparison operators.
    private readonly struct Grade(int level) : IComparable<Grade>
    {
        public int Level { get; } = level;

        int IComparable<Grade>.CompareTo(Grade other) => Level.CompareTo(other.Level);
    }

    private static readonly Product[] Products =
    [
        new("apple", 0, null, new Version(1, 0), new Grade(1)),
        new("banana", 5, 4, new Version(2, 1), new Grade(3)),
        new("cherry", 12, 5, new Version(3, 0), new Grade(2)),
        new(null, 3, 2, new Version(0, 9), new Grade(0)),
    ];

    private static string?[] Codes(ISpecification<Product> specification) =>
        [.. Products.AsQueryable().Where(specification.ToExpression()).Select(p => p.Code)];

    [Fact]
    public void Comparisons_On_Strings_Should_Be_Built_On_String_Compare()
    {
        PropertySpecification<Product, string?> code = Property<Product>.For(p => p.Code);

        Codes(code.GreaterThan("apple")).ShouldBe(["banana", "cherry"]);
        Codes(code.GreaterThanOrEqual("banana")).ShouldBe(["banana", "cherry"]);
        Codes(code.LessThan("banana")).ShouldBe(["apple"]);
        Codes(code.InRange("b", "c")).ShouldBe(["banana"]);
        code.GreaterThan("apple").IsSatisfiedBy(Products[1]).ShouldBeTrue();
    }

    [Fact]
    public void Comparisons_Should_Work_For_Types_Without_Comparison_Operators()
    {
        Codes(Property<Product>.For(p => p.Release).GreaterThan(new Version(1, 5))).ShouldBe(["banana", "cherry"]);
        Codes(Property<Product>.For(p => p.Grade).GreaterThanOrEqual(new Grade(2))).ShouldBe(["banana", "cherry"]);
        Codes(Property<Product>.For(p => p.Stock).InRangeExclusive(0, 12)).ShouldBe(["banana", null]);
    }

    [Fact]
    public void IsNull_On_A_Non_Nullable_Value_Type_Should_Never_Be_Satisfied()
    {
        Codes(Property<Product>.For(p => p.Stock).IsNull()).ShouldBeEmpty();
        Codes(Property<Product>.For(p => p.Stock).IsNotNull()).Length.ShouldBe(Products.Length);
        Codes(Property<Product>.For(p => p.Rating).IsNull()).ShouldBe(["apple"]);
        Codes(Property<Product>.For(p => p.Rating).IsNotNull()).ShouldBe(["banana", "cherry", null]);
    }

    [Fact]
    public void Property_Builders_Should_Reject_Null_Arguments()
    {
        Should.Throw<ArgumentNullException>(() => ((PropertySpecification<Product, int>)null!).GreaterThan(1));
        Should.Throw<ArgumentNullException>(() => Property<Product>.For(p => p.Stock).In((IEnumerable<int>)null!));
        Should.Throw<ArgumentNullException>(() => Property<Product>.For(p => p.Stock).Matches(null!));
    }
}
