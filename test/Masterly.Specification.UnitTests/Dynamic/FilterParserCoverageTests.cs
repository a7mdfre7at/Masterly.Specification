using Shouldly;

namespace Masterly.Specification.UnitTests;

public class FilterParserCoverageTests
{
    private sealed class Row
    {
        public int Age { get; init; }
        public bool Active { get; init; }
        public decimal Price { get; init; }
    }

    private static readonly Row[] Rows =
    [
        new() { Age = 10, Active = true, Price = -1.5m },
        new() { Age = 20, Active = false, Price = 2m },
        new() { Age = 30, Active = true, Price = 3.25m }
    ];

    private static int[] Ages(string filter) =>
        Rows.AsQueryable().Where(Spec.Parse<Row>(filter).ToExpression()).Select(r => r.Age).ToArray();

    [Theory]
    [InlineData("Age = 20", new[] { 20 })]
    [InlineData("Age <> 20", new[] { 10, 30 })]
    [InlineData("Age eq 20", new[] { 20 })]
    [InlineData("Age NE 20", new[] { 10, 30 })]
    [InlineData("Age gt 20", new[] { 30 })]
    [InlineData("Age ge 20", new[] { 20, 30 })]
    [InlineData("Age lt 20", new[] { 10 })]
    [InlineData("Age le 20", new[] { 10, 20 })]
    [InlineData("Price < -1", new[] { 10 })]
    [InlineData("Price >= 3.25", new[] { 30 })]
    [InlineData("Active && Age > 10", new[] { 30 })]
    [InlineData("Age == 10 || Age == 30", new[] { 10, 30 })]
    [InlineData("! Active", new[] { 20 })]
    [InlineData("Active and not (Age > 10)", new[] { 10 })]
    [InlineData("true and Age > 25", new[] { 30 })]
    [InlineData("false or Age < 15", new[] { 10 })]
    public void Every_Comparison_Spelling_Should_Parse(string filter, int[] expected)
    {
        Ages(filter).ShouldBe(expected);
    }

    [Fact]
    public void A_Number_With_Two_Decimal_Points_Should_Be_Rejected()
    {
        var exception = Should.Throw<SpecificationParseException>(() => FilterRule.Parse("Price == 1.2.3"));

        exception.Message.ShouldBe("'1.2.3' is not a valid number (at position 9)");
        exception.Position.ShouldBe(9);
    }

    [Fact]
    public void A_Whole_Number_Too_Large_For_A_Long_Should_Be_Read_As_A_Decimal()
    {
        FilterRule.Parse("Price == 99999999999999999999").Value.ShouldBe(99999999999999999999m);
    }

    [Fact]
    public void A_Number_Too_Large_For_A_Decimal_Should_Be_Rejected()
    {
        Should.Throw<SpecificationParseException>(() => FilterRule.Parse("Price == 999999999999999999999999999999"))
            .Message.ShouldBe("'999999999999999999999999999999' is not a valid number (at position 9)");
    }

    [Fact]
    public void A_Bare_Field_Followed_By_A_Symbol_Should_Report_The_Symbol()
    {
        Should.Throw<SpecificationParseException>(() => FilterRule.Parse("Active ("))
            .Message.ShouldBe("Unexpected '(' (at position 7)");
        Should.Throw<SpecificationParseException>(() => FilterRule.Parse("Active 5"))
            .Message.ShouldBe("Unexpected '5' (at position 7)");
    }

    [Fact]
    public void A_Bare_Field_Followed_By_A_Word_Should_Report_The_Word()
    {
        Should.Throw<SpecificationParseException>(() => FilterRule.Parse("Active maybe"))
            .Message.ShouldBe("Unexpected 'maybe' (at position 7)");
    }

    [Fact]
    public void TryParse_Should_Return_The_Error_Instead_Of_Throwing()
    {
        Spec.TryParse<Row>("Age >", out var specification, out var error).ShouldBeFalse();

        specification.ShouldBeNull();
        error.ShouldBe("Expected a value but found 'end of filter' (at position 5)");
    }

    [Fact]
    public void TryParse_Should_Return_The_Specification_When_Valid()
    {
        Spec.TryParse<Row>("Age > 15", out var specification, out var error).ShouldBeTrue();

        error.ShouldBeNull();
        specification!.IsSatisfiedBy(new Row { Age = 20 }).ShouldBeTrue();
    }
}
