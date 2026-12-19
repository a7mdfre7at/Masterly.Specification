using Shouldly;

namespace Masterly.Specification.UnitTests;

public class BreakItP3FixCoverageFloatingToDecimalTests
{
    private sealed class Product
    {
        public decimal Price { get; init; }
    }

    [Fact]
    public void Float_Value_On_A_Decimal_Member_Should_Keep_Its_Written_Value()
    {
        FilterRule.Condition("Price", "eq", 0.1f).ToSpecification<Product>()
            .IsSatisfiedBy(new Product { Price = 0.1m }).ShouldBeTrue();
    }

    [Fact]
    public void Double_In_Exponent_Form_On_A_Decimal_Member_Should_Keep_Its_Written_Value()
    {
        FilterRule.Condition("Price", "eq", 1E-05).ToSpecification<Product>()
            .IsSatisfiedBy(new Product { Price = 0.00001m }).ShouldBeTrue();
    }

    [Fact]
    public void Infinite_Double_On_A_Decimal_Member_Should_Be_Refused()
    {
        Should.Throw<SpecificationParseException>(() => FilterRule.Condition("Price", "eq", double.PositiveInfinity).ToSpecification<Product>());
    }
}
