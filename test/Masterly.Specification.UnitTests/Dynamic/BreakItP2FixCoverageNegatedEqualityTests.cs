using Shouldly;

namespace Masterly.Specification.UnitTests;

public class BreakItP2FixCoverageNegatedEqualityTests
{
    [Theory]
    [InlineData("eq", "not (Home.City == 'Amman')")]
    [InlineData("ne", "not (Home.City != 'Amman')")]
    public void Negated_Equality_On_A_Path_Should_Be_Written_Inside_Not(string @operator, string expected)
    {
        FilterRule rule = FilterRule.Condition("Home.City", @operator, "Amman");
        rule.Not = true;

        rule.ToString().ShouldBe(expected);
    }

    [Fact]
    public void Negated_Equality_Without_A_Field_Should_Be_Flipped()
    {
        FilterRule rule = new() { Operator = "eq", Value = 5, Not = true };

        rule.ToString().ShouldBe(" != 5");
    }
}
