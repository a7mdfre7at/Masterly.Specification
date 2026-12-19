using Shouldly;

namespace Masterly.Specification.UnitTests;

public class FilterValuesCoverageTests
{
    private sealed record Address(string City);

    private sealed class Row
    {
        public int Age { get; init; }
        public int? Score { get; init; }
        public string? Name { get; init; }
        public bool Active { get; init; }
        public char Grade { get; init; }
        public decimal Price { get; init; }
        public double Ratio { get; init; }
        public float Weight { get; init; }
        public Guid Id { get; init; }
        public DateTimeOffset Stamp { get; init; }
        public DateOnly Day { get; init; }
        public TimeOnly At { get; init; }
        public TimeSpan Duration { get; init; }
        public Address? Address { get; init; }
    }

    private static readonly Row[] Rows =
    [
        new()
        {
            Age = 18, Score = null, Name = "5", Active = false, Grade = 'A', Price = 1.5m, Ratio = 0.25, Weight = 2f,
            Id = Guid.Parse("11111111-1111-1111-1111-111111111111"),
            Stamp = new DateTimeOffset(2024, 1, 1, 0, 0, 0, TimeSpan.Zero),
            Day = new DateOnly(2024, 1, 2), At = new TimeOnly(9, 30), Duration = TimeSpan.FromHours(2),
            Address = new Address("Amman")
        },
        new()
        {
            Age = 40, Score = 1, Name = "Bob", Active = true, Grade = 'B', Price = 3m, Ratio = 1e301, Weight = 5f,
            Id = Guid.Parse("22222222-2222-2222-2222-222222222222"),
            Stamp = new DateTimeOffset(2023, 6, 1, 0, 0, 0, TimeSpan.Zero),
            Day = new DateOnly(2023, 5, 5), At = new TimeOnly(14, 0), Duration = TimeSpan.FromMinutes(5)
        }
    ];

    private static int[] Ages(ISpecification<Row> spec) => Rows.AsQueryable().Where(spec.ToExpression()).Select(r => r.Age).ToArray();

    private static string ParseError(string filter) =>
        Should.Throw<SpecificationParseException>(() => Spec.Parse<Row>(filter)).Message;

    [Fact]
    public void Json_False_Should_Be_Read_As_A_Boolean()
    {
        Ages(Spec.FromJson<Row>("""{"field":"Active","operator":"eq","value":false}""")).ShouldBe([18]);
    }

    [Fact]
    public void Json_Null_Inside_A_List_Should_Match_A_Null_Value()
    {
        Ages(Spec.FromJson<Row>("""{"field":"Score","operator":"in","value":[1,null]}""")).ShouldBe([18, 40]);
    }

    [Fact]
    public void Json_Object_Value_Should_Be_Rejected()
    {
        Should.Throw<SpecificationParseException>(() => Spec.FromJson<Row>("""{"field":"Age","value":{"a":1}}"""))
            .Message.ShouldBe("A filter value must be a string, number, boolean, null or an array of those.");
    }

    [Fact]
    public void Json_Number_Too_Large_For_A_Decimal_Should_Be_Read_As_A_Double()
    {
        Ages(Spec.FromJson<Row>("""{"field":"Ratio","operator":"gt","value":1e300}""")).ShouldBe([40]);
    }

    [Fact]
    public void Null_Should_Be_Rejected_For_A_Non_Nullable_Value_Type()
    {
        ParseError("Age in (1, null)").ShouldBe("Cannot use value null for field 'Age' of type Int32.");
        ParseError("Age > null").ShouldBe("Cannot use value null for field 'Age' of type Int32.");
    }

    [Fact]
    public void Null_Should_Be_Accepted_For_A_Nullable_Value_Type()
    {
        Ages(Spec.Parse<Row>("Score in (null)")).ShouldBe([18]);
    }

    [Fact]
    public void A_Number_Should_Be_Converted_To_Text_For_A_String_Field()
    {
        Ages(Spec.Parse<Row>("Name == 5")).ShouldBe([18]);
    }

    private sealed class NullText
    {
        public override string? ToString() => null;
    }

    [Fact]
    public void A_Value_Without_Text_Should_Be_Compared_As_Empty_Text()
    {
        var rows = new[] { new Row { Age = 1, Name = "" }, new Row { Age = 2, Name = "x" } };

        var spec = FilterRule.Condition("Name", "eq", new NullText()).ToSpecification<Row>();

        rows.Where(spec.IsSatisfiedBy).Select(r => r.Age).ShouldBe([1]);
    }

    [Fact]
    public void A_Number_Should_Be_Rejected_For_A_Field_That_Is_Not_Numeric()
    {
        ParseError("Id == 5").ShouldBe("Cannot use value 5 for field 'Id' of type Guid.");
    }

    [Fact]
    public void Text_Should_Be_Rejected_For_A_Field_It_Cannot_Describe()
    {
        ParseError("Grade == 'AB'").ShouldBe("Cannot use value \"AB\" for field 'Grade' of type Char.");
        ParseError("Address == 'Amman'").ShouldBe("Cannot use value \"Amman\" for field 'Address' of type Address.");
    }

    [Fact]
    public void Text_That_Does_Not_Parse_Should_Be_Rejected_With_The_Parse_Error_Inside()
    {
        var exception = Should.Throw<SpecificationParseException>(() => Spec.Parse<Row>("Active == 'yes'"));

        exception.Message.ShouldBe("Cannot use value \"yes\" for field 'Active' of type Boolean.");
        exception.InnerException.ShouldBeOfType<FormatException>();
    }

    [Theory]
    [InlineData("Stamp >= '2024-01-01T00:00:00Z'", 18)]
    [InlineData("Day == '2024-01-02'", 18)]
    [InlineData("At < '12:00'", 18)]
    [InlineData("Duration > '01:00:00'", 18)]
    [InlineData("Active == 'true'", 40)]
    [InlineData("Grade == 'B'", 40)]
    [InlineData("Age == '40'", 40)]
    [InlineData("Price == '1.5'", 18)]
    [InlineData("Weight > '4.5'", 40)]
    public void Text_Should_Be_Converted_To_The_Field_Type(string filter, int expectedAge)
    {
        Ages(Spec.Parse<Row>(filter)).ShouldBe([expectedAge]);
    }

    [Fact]
    public void A_Fractional_Floating_Point_Value_Should_Be_Rejected_For_A_Whole_Number_Field()
    {
        Should.Throw<SpecificationParseException>(() => FilterRule.Condition("Age", "eq", 1.5).ToSpecification<Row>())
            .Message.ShouldBe("Cannot use value 1.5 for field 'Age' of type Int32.");
        Should.Throw<SpecificationParseException>(() => FilterRule.Condition("Age", "eq", 1.5f).ToSpecification<Row>())
            .Message.ShouldBe("Cannot use value 1.5 for field 'Age' of type Int32.");
    }

    [Fact]
    public void A_Whole_Floating_Point_Value_Should_Be_Accepted_For_A_Whole_Number_Field()
    {
        Ages(FilterRule.Condition("Age", "eq", 40.0).ToSpecification<Row>()).ShouldBe([40]);
        Ages(FilterRule.Condition("Age", "eq", 18f).ToSpecification<Row>()).ShouldBe([18]);
    }
}
