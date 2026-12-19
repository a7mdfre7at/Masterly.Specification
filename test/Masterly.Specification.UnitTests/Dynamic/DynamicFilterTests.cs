using System.Linq.Expressions;
using System.Reflection;
using Shouldly;

namespace Masterly.Specification.UnitTests;

public class DynamicFilterTests
{
    private enum Status
    {
        Pending,
        Active,
        Suspended
    }

    private class Address
    {
        public string City { get; init; } = "";
    }

    private class Customer
    {
        public string Name { get; init; } = "";
        public int Age { get; init; }
        public decimal Balance { get; init; }
        public bool IsActive { get; init; }
        public Status Status { get; init; }
        public string? Email { get; init; }
        public int? Score { get; init; }
        public DateTime JoinedAt { get; init; }
        public Guid Id { get; init; }
        public Address? Address { get; init; }
        public List<string> Tags { get; init; } = [];
        public string Secret { get; init; } = "";
    }

    private static readonly Guid AliId = Guid.Parse("11111111-1111-1111-1111-111111111111");

    private readonly IQueryable<Customer> _customers = new[]
    {
        new Customer
        {
            Name = "Ali", Age = 30, Balance = 1500.50m, IsActive = true, Status = Status.Active, Email = "ali@example.com",
            Score = 90, JoinedAt = new DateTime(2023, 1, 10), Id = AliId, Address = new Address { City = "Amman" },
            Tags = { "vip", "early" }
        },
        new Customer
        {
            Name = "Bea", Age = 17, Balance = 20m, IsActive = true, Status = Status.Pending, Email = null,
            Score = null, JoinedAt = new DateTime(2024, 5, 1), Id = Guid.NewGuid(), Address = new Address { City = "Berlin" },
            Tags = { "trial" }
        },
        new Customer
        {
            Name = "Cem", Age = 45, Balance = 99000m, IsActive = false, Status = Status.Suspended, Email = "CEM@Example.com",
            Score = 40, JoinedAt = new DateTime(2020, 12, 31), Id = Guid.NewGuid(), Address = null
        },
        new Customer
        {
            Name = "Dana O'Neil", Age = 62, Balance = 0m, IsActive = true, Status = Status.Active, Email = "dana@test.org",
            Score = 75, JoinedAt = new DateTime(2024, 5, 20, 14, 30, 0), Id = Guid.NewGuid(), Address = new Address { City = "Amman" },
            Tags = { "vip" }
        }
    }.AsQueryable();

    private string[] Names(string filter)
        => Names(Spec.Parse<Customer>(filter));

    private string[] Names(string filter, SpecificationParseOptions options)
        => Names(Spec.Parse<Customer>(filter, options));

    [Theory]
    [InlineData("Age >= 30", "Ali,Cem,Dana O'Neil")]
    [InlineData("Age > 30", "Cem,Dana O'Neil")]
    [InlineData("Age < 30", "Bea")]
    [InlineData("Age <= 30", "Ali,Bea")]
    [InlineData("Age == 30", "Ali")]
    [InlineData("Age = 30", "Ali")]
    [InlineData("Age != 30", "Bea,Cem,Dana O'Neil")]
    [InlineData("Age <> 30", "Bea,Cem,Dana O'Neil")]
    [InlineData("Age ge 30 and Age lt 60", "Ali,Cem")]
    [InlineData("Age eq 17 or Age gt 60", "Bea,Dana O'Neil")]
    public void Parse_Should_Support_Comparison_Operators(string filter, string expected)
    {
        Names(filter).ShouldBe(expected.Split(','));
    }

    [Theory]
    [InlineData("Age > 18 and IsActive", "Ali,Dana O'Neil")]
    [InlineData("Age > 18 && IsActive", "Ali,Dana O'Neil")]
    [InlineData("Age < 18 or Balance > 50000", "Bea,Cem")]
    [InlineData("Age < 18 || Balance > 50000", "Bea,Cem")]
    [InlineData("not IsActive", "Cem")]
    [InlineData("!IsActive", "Cem")]
    [InlineData("not (Age > 18 and IsActive)", "Bea,Cem")]
    [InlineData("IsActive == false", "Cem")]
    public void Parse_Should_Support_Logic_And_Bare_Boolean_Fields(string filter, string expected)
    {
        Names(filter).ShouldBe(expected.Split(','));
    }

    [Fact]
    public void Parse_Should_Bind_And_Tighter_Than_Or()
    {
        // Bea OR (Ali AND active) -- not (Bea OR Ali) AND active.
        Names("Name == 'Cem' or Age == 30 and IsActive").ShouldBe(["Ali", "Cem"]);
        Names("(Name == 'Cem' or Age == 30) and IsActive").ShouldBe(["Ali"]);
    }

    [Theory]
    [InlineData("Name contains 'e'", "Bea,Cem,Dana O'Neil")]
    [InlineData("Name startswith 'D'", "Dana O'Neil")]
    [InlineData("Name endswith 'i'", "Ali")]
    [InlineData("Name not contains 'e'", "Ali")]
    [InlineData("Name == \"Ali\"", "Ali")]
    [InlineData("Name == 'Dana O''Neil'", "Dana O'Neil")]
    [InlineData("Name == 'Dana O\\'Neil'", "Dana O'Neil")]
    [InlineData("Name > 'Bea'", "Cem,Dana O'Neil")]
    public void Parse_Should_Support_String_Operators_And_Escapes(string filter, string expected)
    {
        Names(filter).ShouldBe(expected.Split(','));
    }

    [Fact]
    public void Parse_String_Tests_Should_Treat_A_Null_String_As_No_Match()
    {
        // Bea has no email; in memory that would otherwise throw.
        Names("Email contains 'example'").ShouldBe(["Ali"]);
        Names("Email not contains 'example'").ShouldBe(["Bea", "Cem", "Dana O'Neil"]);
    }

    [Theory]
    [InlineData("Age in (17, 45)", "Bea,Cem")]
    [InlineData("Age not in (17, 45)", "Ali,Dana O'Neil")]
    [InlineData("Name in ('Ali', 'Cem', 'Zed')", "Ali,Cem")]
    [InlineData("Status in (Active, Suspended)", "Ali,Cem,Dana O'Neil")]
    [InlineData("Age between 18 and 45", "Ali,Cem")]
    [InlineData("Age not between 18 and 45", "Bea,Dana O'Neil")]
    [InlineData("Age between 18 and 45 and IsActive", "Ali")]
    public void Parse_Should_Support_In_And_Between(string filter, string expected)
    {
        Names(filter).ShouldBe(expected.Split(','));
    }

    [Theory]
    [InlineData("Email is null", "Bea")]
    [InlineData("Email is not null", "Ali,Cem,Dana O'Neil")]
    [InlineData("Email == null", "Bea")]
    [InlineData("Score is null", "Bea")]
    [InlineData("Score > 50", "Ali,Dana O'Neil")]
    [InlineData("Score == 40", "Cem")]
    public void Parse_Should_Support_Null_Checks_And_Nullable_Fields(string filter, string expected)
    {
        Names(filter).ShouldBe(expected.Split(','));
    }

    [Theory]
    [InlineData("Status == Active", "Ali,Dana O'Neil")]
    [InlineData("Status == 'active'", "Ali,Dana O'Neil")]
    [InlineData("Status == 2", "Cem")]
    [InlineData("Status > Pending", "Ali,Cem,Dana O'Neil")]
    [InlineData("Balance >= 1500.5", "Ali,Cem")]
    [InlineData("Balance == 0", "Dana O'Neil")]
    [InlineData("Age > -1 and Balance < 21", "Bea,Dana O'Neil")]
    [InlineData("JoinedAt >= '2024-01-01'", "Bea,Dana O'Neil")]
    [InlineData("JoinedAt == '2024-05-20T14:30:00'", "Dana O'Neil")]
    [InlineData("Id == '11111111-1111-1111-1111-111111111111'", "Ali")]
    public void Parse_Should_Convert_Values_To_The_Field_Type(string filter, string expected)
    {
        Names(filter).ShouldBe(expected.Split(','));
    }

    [Fact]
    public void Parse_Should_Support_Nested_Paths_And_Collection_Contains()
    {
        Names("Tags contains 'vip'").ShouldBe(["Ali", "Dana O'Neil"]);
        Names("Address.City == 'Amman'", new SpecificationParseOptions { NullSafeNavigation = true })
            .ShouldBe(["Ali", "Dana O'Neil"]);
        Names("not (Address.City == 'Amman')", new SpecificationParseOptions { NullSafeNavigation = true })
            .ShouldBe(["Bea", "Cem"]);
    }

    [Fact]
    public void Parse_Should_Resolve_Field_Names_Case_Insensitively()
    {
        Names("age >= 30 AND isactive").ShouldBe(["Ali", "Dana O'Neil"]);
        Names("address.city == 'Berlin'", new SpecificationParseOptions { NullSafeNavigation = true }).ShouldBe(["Bea"]);
    }

    [Fact]
    public void Parse_Should_Accept_True_And_False_As_Whole_Filters()
    {
        Names("true").Length.ShouldBe(4);
        Names("false").ShouldBeEmpty();
        Names("false or Age == 30").ShouldBe(["Ali"]);
    }

    [Fact]
    public void IgnoreCase_Should_Apply_To_Every_String_Operator()
    {
        SpecificationParseOptions options = new() { IgnoreCase = true };

        Names("Email == 'CEM@EXAMPLE.COM'", options).ShouldBe(["Cem"]);
        Names("Email != 'cem@example.com'", options).ShouldBe(["Ali", "Bea", "Dana O'Neil"]);
        Names("Email contains 'EXAMPLE'", options).ShouldBe(["Ali", "Cem"]);
        Names("Name startswith 'ali'", options).ShouldBe(["Ali"]);
        Names("Name in ('ALI', 'bea')", options).ShouldBe(["Ali", "Bea"]);
        Names("Email contains 'EXAMPLE'").ShouldBeEmpty();
    }

    [Fact]
    public void AllowedFields_Should_Reject_Everything_Else()
    {
        SpecificationParseOptions options = new() { AllowedFields = new[] { "Name", "Age", "Address.City" } };

        Names("Age > 18 and name startswith 'A'", options).ShouldBe(["Ali"]);

        SpecificationParseException exception = Should.Throw<SpecificationParseException>(
            () => Spec.Parse<Customer>("Secret == 'x'", options));
        exception.Message.ShouldContain("'Secret' is not allowed");

        Should.Throw<SpecificationParseException>(() => Spec.Parse<Customer>("Address.City == 'x' or Balance > 1", options));
    }

    [Fact]
    public void Parse_Should_Send_Values_As_Parameters_By_Default()
    {
        string parameterized = Spec.Parse<Customer>("Age >= 30").ToExpression().Body.ToString();
        string inlined = Spec.Parse<Customer>("Age >= 30", new SpecificationParseOptions { ParameterizeValues = false })
            .ToExpression().Body.ToString();

        parameterized.ShouldContain(".Value");
        inlined.ShouldBe("(x.Age >= 30)");
    }

    [Theory]
    [InlineData("", "empty")]
    [InlineData("   ", "empty")]
    [InlineData("Age >", "Expected a value")]
    [InlineData("Age >= 18 and", "Expected a field name")]
    [InlineData("(Age >= 18", "Expected ')'")]
    [InlineData("Age >= 18)", "Unexpected ')'")]
    [InlineData("Age >= 18 Name == 'x'", "Unexpected 'Name'")]
    [InlineData("Name == 'unterminated", "Unterminated string")]
    [InlineData("Age # 5", "Unexpected character '#'")]
    [InlineData("Age in 5", "Expected '('")]
    [InlineData("Age between 1 or 5", "Expected 'and'")]
    [InlineData("Age is 5", "Expected 'null'")]
    [InlineData("Age not > 5", "after 'not'")]
    [InlineData("Missing == 1", "Unknown field 'Missing'")]
    [InlineData("Address.Zip == 1", "has no public member 'Zip'")]
    [InlineData("Age == 'old'", """Cannot use value "old" for field 'Age'""")]
    [InlineData("Age == 1.5", "Cannot use value 1.5 for field 'Age'")]
    [InlineData("Age == null", "cannot be compared to null")]
    [InlineData("Status == Unknown", "for field 'Status'")]
    [InlineData("Id == 'not-a-guid'", "for field 'Id'")]
    [InlineData("JoinedAt > 'yesterday'", "for field 'JoinedAt'")]
    [InlineData("Age contains 3", "needs a text or collection field")]
    [InlineData("Age startswith 3", "needs a text field")]
    [InlineData("IsActive > true", "cannot be ordered")]
    [InlineData("Age == true", "for field 'Age'")]
    public void Parse_Should_Report_What_Is_Wrong(string filter, string expectedMessage)
    {
        SpecificationParseException exception = Should.Throw<SpecificationParseException>(() => Spec.Parse<Customer>(filter));

        exception.Message.ShouldContain(expectedMessage);
    }

    [Fact]
    public void Parse_Should_Report_The_Position_Of_A_Syntax_Error()
    {
        SpecificationParseException exception = Should.Throw<SpecificationParseException>(() => Spec.Parse<Customer>("Age >= 18 and # 5"));

        exception.Position.ShouldBe(14);
    }

    [Fact]
    public void Parse_Should_Reject_Excessive_Nesting()
    {
        string filter = new string('(', 100) + "Age > 1" + new string(')', 100);

        Should.Throw<SpecificationParseException>(() => Spec.Parse<Customer>(filter)).Message.ShouldContain("nested more than");
    }

    [Fact]
    public void TryParse_Should_Return_False_With_A_Message_Instead_Of_Throwing()
    {
        Spec.TryParse("Age >= 30", out ISpecification<Customer>? spec, out string? error).ShouldBeTrue();
        error.ShouldBeNull();
        _customers.Count(spec!).ShouldBe(3);

        Spec.TryParse("Age >=", out ISpecification<Customer>? failed, out string? message).ShouldBeFalse();
        failed.ShouldBeNull();
        message!.ShouldContain("Expected a value");
    }

    [Fact]
    public void Parsed_Specifications_Should_Compose_With_Ordinary_Ones()
    {
        ISpecification<Customer> spec = Spec.Parse<Customer>("Age >= 30").And(Spec.Where<Customer>(c => c.IsActive)).Not();

        _customers.Where(spec.ToExpression()).Select(c => c.Name).ShouldBe(["Bea", "Cem"]);
        spec.IsSatisfiedBy(_customers.First()).ShouldBeFalse();
    }

    [Fact]
    public void FromJson_Should_Build_A_Specification_From_Nested_Rules()
    {
        const string json = """
            {
              "logic": "and",
              "rules": [
                { "field": "Age", "operator": ">=", "value": 18 },
                {
                  "logic": "or",
                  "rules": [
                    { "field": "Status", "operator": "eq", "value": "Suspended" },
                    { "field": "Tags", "operator": "contains", "value": "vip" }
                  ]
                }
              ]
            }
            """;

        ISpecification<Customer> spec = Spec.FromJson<Customer>(json);

        _customers.Where(spec.ToExpression()).Select(c => c.Name).ShouldBe(["Ali", "Cem", "Dana O'Neil"]);
    }

    [Fact]
    public void FromJson_Should_Support_Lists_Negation_Null_And_Operator_Aliases()
    {
        Names(Spec.FromJson<Customer>("""{"field":"Age","operator":"in","value":[17,45]}""")).ShouldBe(["Bea", "Cem"]);
        Names(Spec.FromJson<Customer>("""{"field":"Age","operator":"notin","value":[17,45]}""")).ShouldBe(["Ali", "Dana O'Neil"]);
        Names(Spec.FromJson<Customer>("""{"field":"Age","operator":"between","value":[18,45]}""")).ShouldBe(["Ali", "Cem"]);
        Names(Spec.FromJson<Customer>("""{"field":"Email","operator":"isnotnull"}""")).ShouldBe(["Ali", "Cem", "Dana O'Neil"]);
        Names(Spec.FromJson<Customer>("""{"field":"Email","value":null}""")).ShouldBe(["Bea"]);
        Names(Spec.FromJson<Customer>("""{"field":"IsActive","value":true,"not":true}""")).ShouldBe(["Cem"]);
        Names(Spec.FromJson<Customer>("""{"field":"Balance","operator":"gte","value":1500.5}""")).ShouldBe(["Ali", "Cem"]);
        Names(Spec.FromJson<Customer>("""{"logic":"or","not":true,"rules":[{"field":"Age","operator":"lt","value":18},{"field":"Age","operator":"gt","value":60}]}"""))
            .ShouldBe(["Ali", "Cem"]);
    }

    [Theory]
    [InlineData("", "empty")]
    [InlineData("{ not json", "malformed")]
    [InlineData("null", "null")]
    [InlineData("""{"operator":"eq","value":1}""", "needs either a field or nested rules")]
    [InlineData("""{"field":"Age","operator":"roughly","value":1}""", "Unknown operator 'roughly'")]
    [InlineData("""{"logic":"xor","rules":[]}""", "Unknown logic 'xor'")]
    [InlineData("""{"field":"Age","rules":[]}""", "both a field and nested rules")]
    [InlineData("""{"field":"Age","operator":"in","value":5}""", "needs a list of values")]
    [InlineData("""{"field":"Age","operator":"between","value":[1]}""", "needs exactly two values")]
    [InlineData("""{"field":"Age","operator":"eq","value":[1,2]}""", "a list where a single value is expected")]
    [InlineData("""{"field":"Age","operator":"eq","value":{"a":1}}""", "must be a string, number, boolean, null")]
    public void FromJson_Should_Report_What_Is_Wrong(string json, string expectedMessage)
    {
        Should.Throw<SpecificationParseException>(() => Spec.FromJson<Customer>(json)).Message.ShouldContain(expectedMessage);
    }

    [Fact]
    public void FilterRule_Should_Be_Buildable_In_Code()
    {
        FilterRule rule = FilterRule.And(
            FilterRule.Condition("Age", ">=", 18),
            FilterRule.Or(
                FilterRule.Condition("Name", "startswith", "A"),
                FilterRule.Condition("Status", "eq", Status.Suspended)).Negate());

        Names(rule.ToSpecification<Customer>()).ShouldBe(["Dana O'Neil"]);
        rule.ToString().ShouldBe("Age >= 18 and not (Name startswith 'A' or Status == 'Suspended')");
    }

    [Theory]
    [InlineData("Age >= 18 and (Name startswith 'A' or Balance < 100)")]
    [InlineData("Age >= 18 or (Name == 'Bea' and IsActive == true)")]
    [InlineData("not (Age > 18)")]
    [InlineData("Name not contains 'e'")]
    [InlineData("Age not in (17, 45)")]
    [InlineData("Age between 18 and 45")]
    [InlineData("Email is not null")]
    [InlineData("Name == 'Dana O''Neil'")]
    [InlineData("Balance >= 1500.5")]
    [InlineData("not (Age > 18 and IsActive == true)")]
    public void FilterRule_Text_Should_Round_Trip(string filter)
    {
        FilterRule rule = FilterRule.Parse(filter);

        rule.ToString().ShouldBe(filter);
        Names(FilterRule.Parse(rule.ToString()).ToSpecification<Customer>()).ShouldBe(Names(filter));
    }

    [Fact]
    public void FilterRule_Text_Should_Parenthesise_An_And_Inside_An_Or()
    {
        FilterRule.Parse("Age >= 18 or Name == 'Bea' and IsActive").ToString()
            .ShouldBe("Age >= 18 or (Name == 'Bea' and IsActive == true)");
    }

    [Fact]
    public void FilterRule_Text_Should_Escape_Quotes_And_Backslashes()
    {
        const string awkward = @"C:\dir\\share 'quoted' ends with \";
        FilterRule rule = FilterRule.Condition("Name", "eq", awkward);

        FilterRule restored = FilterRule.Parse(rule.ToString());

        restored.Value.ShouldBe(awkward);
    }

    [Fact]
    public void FilterRule_Json_Should_Round_Trip()
    {
        FilterRule rule = FilterRule.Parse("Age >= 18 and (Name in ('Ali', 'Cem') or Email is not null) and not IsActive");

        string json = rule.ToJson();
        FilterRule restored = FilterRule.FromJson(json);

        json.ShouldBe("""{"logic":"and","rules":[{"field":"Age","operator":"ge","value":18},{"logic":"or","rules":[{"field":"Name","operator":"in","value":["Ali","Cem"]},{"field":"Email","operator":"isnull","not":true}]},{"field":"IsActive","operator":"eq","value":true,"not":true}]}""");
        restored.ToString().ShouldBe(rule.ToString());
        Names(restored.ToSpecification<Customer>()).ShouldBe(["Cem"]);
    }

    [Fact]
    public void ToFilterString_Should_Describe_A_Specification_Written_In_Code()
    {
        int minimumAge = 18;
        string[] cities = ["Amman", "Irbid"];
        ISpecification<Customer> spec = Spec.Where<Customer>(c =>
            c.Age >= minimumAge
            && (c.Status == Status.Active || c.Name.StartsWith("A"))
            && !c.IsActive
            && cities.Contains(c.Address!.City)
            && c.Email != null
            && c.Tags.Contains("vip"));

        spec.ToFilterString().ShouldBe(
            "Age >= 18 and (Status == 'Active' or Name startswith 'A') and IsActive != true "
            + "and Address.City in ('Amman', 'Irbid') and Email is not null and Tags contains 'vip'");
    }

    [Fact]
    public void ToFilterString_Should_Handle_Values_On_The_Left_And_Nullable_Members()
    {
        Spec.Where<Customer>(c => 18 <= c.Age).ToFilterString().ShouldBe("Age >= 18");
        Spec.Where<Customer>(c => c.Score.HasValue && c.Score.Value > 50).ToFilterString().ShouldBe("Score is not null and Score > 50");
        Spec.Where<Customer>(c => c.JoinedAt < new DateTime(2024, 1, 1)).ToFilterString().ShouldStartWith("JoinedAt < '2024-01-01T00:00:00");
    }

    [Fact]
    public void Specifications_Should_Survive_A_Round_Trip_Through_Text_And_Json()
    {
        ISpecification<Customer>[] specs =
        [
            Spec.Where<Customer>(c => c.Age >= 18 && c.Balance < 50000m),
            Spec.Where<Customer>(c => c.Status == Status.Active || !c.IsActive),
            Property<Customer>.For(c => c.Name).StartsWith("A").Or(Property<Customer>.For(c => c.Age).In(17, 62)),
            Property<Customer>.For(c => c.Age).InRange(18, 45).Not(),
            Spec.Parse<Customer>("Name contains 'e' and Email is not null"),
            Spec.Parse<Customer>("JoinedAt >= '2024-01-01' and Id != '11111111-1111-1111-1111-111111111111'"),
            Spec.Where<Customer>(c => c.Score > 50).Xor(Spec.Where<Customer>(c => c.IsActive))
        ];

        foreach (ISpecification<Customer> spec in specs)
        {
            string[] expected = Names(spec);

            Names(Spec.Parse<Customer>(spec.ToFilterString())).ShouldBe(expected, spec.ToFilterString());
            Names(Spec.FromJson<Customer>(spec.ToJson())).ShouldBe(expected, spec.ToJson());
        }
    }

    [Fact]
    public void Span_Based_Contains_Should_Read_As_A_List_Membership_Test()
    {
        // From C# 14, "cities.Contains(c.Name)" in a lambda compiles to MemoryExtensions.Contains over a
        // ReadOnlySpan created by op_Implicit. Build that shape by hand, so it is covered whichever language
        // version compiles the tests.
        ParameterExpression customer = Expression.Parameter(typeof(Customer), "c");
        MethodInfo toSpan = typeof(ReadOnlySpan<string>).GetMethod("op_Implicit", [typeof(string[])])!;
        MethodInfo contains = typeof(MemoryExtensions).GetMethods()
            .Single(m => m.Name == nameof(MemoryExtensions.Contains) && m.GetParameters().Length == 2
                && m.GetParameters()[0].ParameterType.GetGenericTypeDefinition() == typeof(ReadOnlySpan<>))
            .MakeGenericMethod(typeof(string));

        Expression body = Expression.Call(
            contains,
            Expression.Call(toSpan, Expression.Constant(new[] { "Ali", "Cem" })),
            Expression.Property(customer, nameof(Customer.Name)));
        ISpecification<Customer> spec = new ExpressionSpecification<Customer>(
            Expression.Lambda<Func<Customer, bool>>(body, customer));

        spec.ToFilterString().ShouldBe("Name in ('Ali', 'Cem')");
        spec.Describe().ShouldBe("""["Ali", "Cem"].Contains(Name)""");
        Names(Spec.Parse<Customer>(spec.ToFilterString())).ShouldBe(["Ali", "Cem"]);
    }

    [Fact]
    public void ToFilterRule_Should_Reject_Conditions_It_Cannot_Express()
    {
        ISpecification<Customer> spec = Spec.Where<Customer>(c => c.Name.Length > 3 && c.Name.ToUpper() == "ALI");

        Should.Throw<NotSupportedException>(() => spec.ToFilterRule()).Message.ShouldContain("cannot be expressed as a filter rule");
        spec.TryToFilterRule(out FilterRule? rule).ShouldBeFalse();
        rule.ShouldBeNull();

        Spec.Where<Customer>(c => c.Age > 1).TryToFilterRule(out FilterRule? supported).ShouldBeTrue();
        supported!.Field.ShouldBe("Age");
    }

    private string[] Names(ISpecification<Customer> spec)
        => _customers.Where(spec.ToExpression()).Select(c => c.Name).ToArray();
}
