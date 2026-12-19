using System.Linq.Expressions;
using Shouldly;

namespace Masterly.Specification.UnitTests;

public class ComparisonInverterCoverageTests
{
    // Equality whose negation is deliberately not the "!=" operator a reader would expect.
    private readonly record struct Code(int Value)
    {
        public static bool operator ==(Code left, int right) => left.Value == right;

        public static bool operator !=(Code left, int right) => left.Value != right;
    }

    // Only the int-on-the-left forms exist, so "5 < length" cannot be mirrored to "length > 5".
    private readonly record struct Meters(int Value)
    {
        public static bool operator <(int left, Meters right) => left < right.Value;

        public static bool operator >(int left, Meters right) => left > right.Value;
    }

    private sealed class Item
    {
        public int Age { get; init; }
        public bool Flag { get; init; }
        public double Ratio { get; init; }
        public float Single { get; init; }
        public decimal Price { get; init; }
        public Code Code { get; init; }
        public Meters Length { get; init; }
    }

    private static ISpecification<Item> Where(Expression<Func<Item, bool>> expression) => Spec.Where(expression);

    [Fact]
    public void Simplify_Should_Invert_Decimal_Comparisons()
    {
        ISpecification<Item> simplified = Where(i => i.Price < 5m).Not().Simplify();

        simplified.Describe().ShouldBe("Price >= 5");
        simplified.IsSatisfiedBy(new Item { Price = 5m }).ShouldBeTrue();
        simplified.IsSatisfiedBy(new Item { Price = 4m }).ShouldBeFalse();
    }

    [Fact]
    public void Simplify_Should_Invert_Every_Integer_Ordering_Comparison()
    {
        Where(i => i.Age < 3).Not().Simplify().Describe().ShouldBe("Age >= 3");
        Where(i => i.Age <= 3).Not().Simplify().Describe().ShouldBe("Age > 3");
        Where(i => i.Age > 3).Not().Simplify().Describe().ShouldBe("Age <= 3");
        Where(i => i.Age >= 3).Not().Simplify().Describe().ShouldBe("Age < 3");
        Where(i => i.Age <= 3).Not().Simplify().IsSatisfiedBy(new Item { Age = 4 }).ShouldBeTrue();
        Where(i => i.Age <= 3).Not().Simplify().IsSatisfiedBy(new Item { Age = 3 }).ShouldBeFalse();
    }

    [Fact]
    public void Simplify_Should_Not_Invert_Floating_Point_Ordering_Comparisons()
    {
        ISpecification<Item> ratio = Where(i => i.Ratio < 0.5).Not().Simplify();
        ISpecification<Item> single = Where(i => i.Single > 0.5f).Not().Simplify();

        ratio.Describe().ShouldBe("NOT Ratio < 0.5");
        single.Describe().ShouldBe("NOT Single > 0.5");

        // NaN is neither below nor at-or-above 0.5, so only the negation is true for it.
        ratio.IsSatisfiedBy(new Item { Ratio = double.NaN }).ShouldBeTrue();
        single.IsSatisfiedBy(new Item { Single = float.NaN }).ShouldBeTrue();
    }

    [Fact]
    public void Simplify_Should_Not_Invert_A_User_Defined_Comparison()
    {
        ISpecification<Item> simplified = Where(i => i.Code == 3).Not().Simplify();

        simplified.Describe().ShouldBe("NOT Code == 3");
        simplified.IsSatisfiedBy(new Item { Code = new Code(4) }).ShouldBeTrue();
        simplified.IsSatisfiedBy(new Item { Code = new Code(3) }).ShouldBeFalse();
    }

    [Fact]
    public void Analyze_Should_Move_A_Constant_To_The_Right_Of_Every_Comparison()
    {
        Where(i => 18 == i.Age).Analyze().Conditions.ShouldBe(["Age == 18"]);
        Where(i => 18 != i.Age).Analyze().Conditions.ShouldBe(["Age == 18"]);
        Where(i => 18 <= i.Age).Analyze().Conditions.ShouldBe(["Age >= 18"]);
        Where(i => 18 >= i.Age).Analyze().Conditions.ShouldBe(["Age <= 18"]);
        Where(i => 18 < i.Age).Analyze().Conditions.ShouldBe(["Age <= 18"]);
        Where(i => 18 > i.Age).Analyze().Conditions.ShouldBe(["Age >= 18"]);
    }

    [Fact]
    public void IsEquivalentTo_Should_Recognise_A_Comparison_Written_Either_Way_Round()
    {
        Where(i => 18 < i.Age).IsEquivalentTo(Where(i => i.Age > 18)).ShouldBeTrue();
        Where(i => 18 > i.Age).IsEquivalentTo(Where(i => i.Age < 18)).ShouldBeTrue();
        Where(i => 18 != i.Age).IsEquivalentTo(Where(i => !(i.Age == 18))).ShouldBeTrue();
        Where(i => 18 <= i.Age).IsMutuallyExclusiveWith(Where(i => i.Age < 18)).ShouldBeTrue();
    }

    [Fact]
    public void Analyze_Should_Leave_A_Constant_On_The_Left_Of_A_Non_Comparison()
    {
        bool on = true;

        Where(i => on & i.Flag).Analyze().Conditions.ShouldBe(["true & Flag"]);
    }

    [Fact]
    public void Analyze_Should_Leave_A_Comparison_That_Has_No_Mirrored_Operator()
    {
        SpecificationAnalysis analysis = Where(i => 5 < i.Length).Analyze();

        analysis.Conditions.ShouldBe(["5 < Length"]);
        analysis.IsContingent.ShouldBeTrue();
        Where(i => 5 < i.Length).IsSatisfiedBy(new Item { Length = new Meters(6) }).ShouldBeTrue();
    }
}
