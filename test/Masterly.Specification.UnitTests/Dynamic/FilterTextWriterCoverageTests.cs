using Shouldly;

namespace Masterly.Specification.UnitTests;

public class FilterTextWriterCoverageTests
{
    private enum Status
    {
        Active,
        Closed
    }

    private sealed class Row
    {
        public double Ratio { get; init; }
        public float Weight { get; init; }
    }

    private sealed class NullText
    {
        public override string? ToString() => null;
    }

    [Fact]
    public void Empty_Groups_Should_Be_Written_As_Constants()
    {
        FilterRule.And().ToString().ShouldBe("true");
        FilterRule.Or().ToString().ShouldBe("false");
        FilterRule.And().Negate().ToString().ShouldBe("false");
        FilterRule.Or().Negate().ToString().ShouldBe("true");
    }

    [Fact]
    public void A_Negated_Group_Should_Be_Wrapped_In_Not()
    {
        FilterRule.Or(FilterRule.Condition("Age", "gt", 1), FilterRule.Condition("Age", "lt", 0)).Negate().ToString()
            .ShouldBe("not (Age > 1 or Age < 0)");
    }

    [Fact]
    public void ToJson_Should_Write_Indented_Json_When_Asked()
    {
        var rule = FilterRule.Condition("Age", "ge", 18);

        rule.ToJson().ShouldBe("""{"field":"Age","operator":"ge","value":18}""");
        rule.ToJson(indented: true).ReplaceLineEndings().ShouldBe(
            """
            {
              "field": "Age",
              "operator": "ge",
              "value": 18
            }
            """.ReplaceLineEndings());
        FilterRule.FromJson(rule.ToJson(indented: true)).ToString().ShouldBe("Age >= 18");
    }

    [Fact]
    public void An_Unknown_Operator_Should_Be_Rejected()
    {
        Should.Throw<SpecificationParseException>(() => FilterRule.Condition("Age", "approx", 1).ToString())
            .Message.ShouldBe("Unknown operator 'approx' on field 'Age'.");
    }

    [Fact]
    public void An_Unknown_Logic_Should_Be_Rejected()
    {
        var group = new FilterRule { Logic = "xor", Rules = [FilterRule.Condition("Age", "eq", 1)] };

        Should.Throw<SpecificationParseException>(() => group.ToString())
            .Message.ShouldBe("Unknown logic 'xor'. Use 'and' or 'or'.");
    }

    [Theory]
    [InlineData("eq", false, "Age == 5")]
    [InlineData("eq", true, "Age != 5")]
    [InlineData("ne", false, "Age != 5")]
    [InlineData("ne", true, "Age == 5")]
    [InlineData("gt", false, "Age > 5")]
    [InlineData("gt", true, "not (Age > 5)")]
    [InlineData("ge", true, "not (Age >= 5)")]
    [InlineData("lt", true, "not (Age < 5)")]
    [InlineData("le", true, "not (Age <= 5)")]
    [InlineData("contains", true, "Age not contains 5")]
    [InlineData("startswith", false, "Age startswith 5")]
    [InlineData("endswith", true, "Age not endswith 5")]
    [InlineData("isnull", false, "Age is null")]
    [InlineData("isnull", true, "Age is not null")]
    public void Every_Operator_Should_Be_Written_With_Its_Negation(string @operator, bool negated, string expected)
    {
        var rule = FilterRule.Condition("Age", @operator, 5);

        (negated ? rule.Negate() : rule).ToString().ShouldBe(expected);
    }

    [Fact]
    public void In_And_Between_Should_Be_Written_With_Their_Negations()
    {
        FilterRule.Condition("Age", "nin", new[] { 1, 2 }).ToString().ShouldBe("Age not in (1, 2)");
        FilterRule.Condition("Age", "between", new[] { 1, 9 }).Negate().ToString().ShouldBe("Age not between 1 and 9");
        FilterRule.Condition("Age", "notbetween", new[] { 1, 9 }).ToString().ShouldBe("Age not between 1 and 9");
    }

    [Fact]
    public void Between_Without_Exactly_Two_Values_Should_Be_Rejected()
    {
        Should.Throw<SpecificationParseException>(() => FilterRule.Condition("Age", "between", new[] { 1 }).ToString())
            .Message.ShouldBe("'between' on field 'Age' needs exactly two values.");
        Should.Throw<SpecificationParseException>(() => FilterRule.Condition("Age", "between", 1).ToString())
            .Message.ShouldBe("'between' on field 'Age' needs exactly two values.");
    }

    [Fact]
    public void In_Without_A_List_Should_Be_Rejected()
    {
        // Writing "Age in ()" would read back as a filter that matches nothing.
        Should.Throw<SpecificationParseException>(() => FilterRule.Condition("Age", "in", 5).ToString())
            .Message.ShouldBe("'in' on field 'Age' needs a list of values.");
    }

    [Fact]
    public void Values_Of_Every_Type_Should_Be_Written_In_Their_Literal_Form()
    {
        static string Write(object? value) => FilterRule.Condition("F", "eq", value).ToString();

        Write(null).ShouldBe("F == null");
        Write(false).ShouldBe("F == false");
        Write(true).ShouldBe("F == true");
        Write("it's a\\b").ShouldBe("F == 'it''s a\\\\b'");
        Write(new DateTime(2024, 1, 2, 3, 4, 5, DateTimeKind.Utc)).ShouldBe("F == '2024-01-02T03:04:05.0000000Z'");
        Write(new DateTimeOffset(2024, 1, 2, 3, 4, 5, TimeSpan.FromHours(3))).ShouldBe("F == '2024-01-02T03:04:05.0000000+03:00'");
        Write(new DateOnly(2024, 1, 2)).ShouldBe("F == '2024-01-02'");
        Write(new TimeOnly(3, 4, 5)).ShouldBe("F == '03:04:05.0000000'");
        Write(new TimeSpan(1, 2, 3, 4)).ShouldBe("F == '1.02:03:04'");
        Write(Status.Closed).ShouldBe("F == 'Closed'");
        Write(Guid.Parse("8c1f2a4e-0000-0000-0000-000000000001")).ShouldBe("F == '8c1f2a4e-0000-0000-0000-000000000001'");
        Write('x').ShouldBe("F == 'x'");
        Write((sbyte)-1).ShouldBe("F == -1");
        Write((byte)2).ShouldBe("F == 2");
        Write((short)-3).ShouldBe("F == -3");
        Write((ushort)4).ShouldBe("F == 4");
        Write(5u).ShouldBe("F == 5");
        Write(-6L).ShouldBe("F == -6");
        Write(7UL).ShouldBe("F == 7");
        Write(8.25m).ShouldBe("F == 8.25");
        Write(new Uri("https://example.com/a")).ShouldBe("F == 'https://example.com/a'");
        Write(new NullText()).ShouldBe("F == ''");
    }

    [Fact]
    public void Floating_Point_Values_Should_Be_Written_So_They_Read_Back_Exactly()
    {
        static string Write(object value) => FilterRule.Condition("F", "eq", value).ToString();

        Write(0.1).ShouldBe("F == 0.1");
        Write(0.1f).ShouldBe("F == 0.1");
        Write(1e300).ShouldBe("F == '1E+300'");
        Write(1e-30).ShouldBe("F == '1E-30'");
        Write(double.NaN).ShouldBe("F == 'NaN'");
        Write(float.PositiveInfinity).ShouldBe("F == 'Infinity'");
        Write(3.4e38f).ShouldBe("F == '3.4E+38'");
    }

    [Fact]
    public void Quoted_Floating_Point_Values_Should_Parse_Back_To_The_Same_Number()
    {
        var rows = new[] { new Row { Ratio = 1e300, Weight = 1e-30f }, new Row { Ratio = 1, Weight = 1 } };

        var ratio = Spec.Parse<Row>(FilterRule.Condition("Ratio", "eq", 1e300).ToString());
        var weight = Spec.Parse<Row>(FilterRule.Condition("Weight", "eq", 1e-30f).ToString());

        rows.Count(ratio.IsSatisfiedBy).ShouldBe(1);
        rows.Count(weight.IsSatisfiedBy).ShouldBe(1);
    }

    [Fact]
    public void Write_Should_Reject_A_Null_Rule_Inside_A_Group()
    {
        Should.Throw<ArgumentNullException>(() => FilterRule.And((FilterRule)null!).ToString()).ParamName.ShouldBe("rule");
    }
}
