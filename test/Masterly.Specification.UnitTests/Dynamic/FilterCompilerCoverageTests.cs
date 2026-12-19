using System.Collections;
using System.Collections.Immutable;
using Shouldly;

namespace Masterly.Specification.UnitTests;

public class FilterCompilerCoverageTests
{
    private enum Status
    {
        Active,
        Suspended,
        Closed
    }

    private sealed record Address(string City);

    // A collection that is a value type, so it can never be null.
    private readonly struct Bag(params int[] items) : IEnumerable<int>
    {
        private readonly int[] _items = items;

        public IEnumerator<int> GetEnumerator() => ((IEnumerable<int>)(_items ?? [])).GetEnumerator();

        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }

    private sealed class Row
    {
        public int Age { get; init; }
        public string? Name { get; init; }
        public Status? MaybeStatus { get; init; }
        public Address? Address { get; init; }
        public List<string> Tags { get; init; } = [];
        public IEnumerable<int> Numbers { get; init; } = [];
        public Bag Codes { get; init; }
        public ImmutableArray<int> Flags { get; init; } = [];

        public string Secret
        {
            set { }
        }

        public int this[int index] => index;

        public int Visits;
    }

    private static readonly Row[] Rows =
    [
        new() { Age = 18, Name = "Alice", MaybeStatus = Status.Active, Tags = ["vip"], Numbers = [1, 2], Codes = new Bag(3), Flags = [7] },
        new() { Age = 30, Name = null, MaybeStatus = Status.Closed, Address = new Address("Amman"), Numbers = [5], Codes = new Bag(4), Flags = [8] },
        new() { Age = 45, Name = "Carl", MaybeStatus = null, Visits = 3 }
    ];

    private static int[] Ages(ISpecification<Row> spec) => Rows.AsQueryable().Where(spec.ToExpression()).Select(r => r.Age).ToArray();

    private static string ParseError(string filter) =>
        Should.Throw<SpecificationParseException>(() => Spec.Parse<Row>(filter)).Message;

    [Theory]
    [InlineData("Age == 30", new[] { 30 })]
    [InlineData("Age != 30", new[] { 18, 45 })]
    [InlineData("Age > 30", new[] { 45 })]
    [InlineData("Age >= 30", new[] { 30, 45 })]
    [InlineData("Age < 30", new[] { 18 })]
    [InlineData("Age <= 30", new[] { 18, 30 })]
    [InlineData("Age between 20 and 40", new[] { 30 })]
    [InlineData("Age not between 20 and 40", new[] { 18, 45 })]
    [InlineData("Name contains 'l'", new[] { 18, 45 })]
    [InlineData("Name not contains 'l'", new[] { 30 })]
    [InlineData("Name startswith 'A'", new[] { 18 })]
    [InlineData("Name endswith 'l'", new[] { 45 })]
    [InlineData("Tags contains 'vip'", new[] { 18 })]
    [InlineData("Age in (18, 45)", new[] { 18, 45 })]
    [InlineData("Age not in (18, 45)", new[] { 30 })]
    [InlineData("Name is null", new[] { 30 })]
    [InlineData("Name is not null", new[] { 18, 45 })]
    public void Every_Operator_Should_Filter_In_Memory(string filter, int[] expected)
    {
        Ages(Spec.Parse<Row>(filter)).ShouldBe(expected);
    }

    [Fact]
    public void A_Null_Rule_Inside_A_Json_Group_Should_Be_Rejected()
    {
        Should.Throw<SpecificationParseException>(() => Spec.FromJson<Row>("""{"rules":[null]}"""))
            .Message.ShouldBe("A filter group contains a null rule.");
    }

    [Fact]
    public void A_Json_Group_Without_Logic_Should_Be_A_Conjunction()
    {
        var spec = Spec.FromJson<Row>("""{"rules":[{"field":"Age","operator":"ge","value":20},{"field":"Age","operator":"le","value":40}]}""");

        Ages(spec).ShouldBe([30]);
    }

    [Fact]
    public void Ordering_On_A_Nullable_Enum_Should_Compare_The_Underlying_Values()
    {
        Ages(Spec.Parse<Row>("MaybeStatus > 'Active'")).ShouldBe([30]);
        Ages(Spec.Parse<Row>("MaybeStatus <= Suspended")).ShouldBe([18]);
    }

    [Fact]
    public void A_Text_Operator_Without_A_Value_Should_Be_Rejected()
    {
        ParseError("Name startswith null").ShouldBe("'startswith' on field 'Name' needs a value.");
        ParseError("Name endswith null").ShouldBe("'endswith' on field 'Name' needs a value.");
    }

    [Fact]
    public void Is_Null_On_A_Field_That_Cannot_Be_Null_Should_Match_Nothing()
    {
        Ages(Spec.Parse<Row>("Age is null")).ShouldBeEmpty();
        Ages(Spec.Parse<Row>("Age is not null")).ShouldBe([18, 30, 45]);
    }

    [Fact]
    public void An_Empty_In_List_Should_Match_Nothing()
    {
        Ages(Spec.Parse<Row>("Age in ()")).ShouldBeEmpty();
        Ages(Spec.Parse<Row>("Age not in ()")).ShouldBe([18, 30, 45]);
    }

    [Fact]
    public void Contains_Should_Work_On_A_Field_Declared_As_IEnumerable()
    {
        Ages(Spec.Parse<Row>("Numbers contains 5")).ShouldBe([30]);
    }

    [Fact]
    public void Contains_Should_Work_On_A_Collection_That_Is_A_Value_Type()
    {
        Ages(Spec.Parse<Row>("Codes contains 4")).ShouldBe([30]);
        Ages(Spec.Parse<Row>("Flags contains 7")).ShouldBe([18]);
        Ages(Spec.Parse<Row>("Flags not contains 7")).ShouldBe([30, 45]);
        Spec.Parse<Row>("Codes contains 4").ToFilterString().ShouldBe("Codes contains 4");
    }

    [Fact]
    public void An_Empty_Segment_In_A_Field_Path_Should_Be_Rejected()
    {
        ParseError("Address..City == 'x'").ShouldBe("Unknown field 'Address..City': type Address has no public member ''.");
        ParseError("Address. == 'x'").ShouldBe("Unknown field 'Address.': type Address has no public member ''.");
    }

    [Fact]
    public void A_Member_That_Cannot_Be_Read_Should_Be_Rejected()
    {
        ParseError("Secret == 'x'").ShouldBe("Unknown field 'Secret': type Row has no public member 'Secret'.");
        ParseError("Item == 1").ShouldBe("Unknown field 'Item': type Row has no public member 'Item'.");
    }

    [Fact]
    public void A_Public_Field_Should_Be_Usable_In_A_Filter()
    {
        Ages(Spec.Parse<Row>("visits > 1")).ShouldBe([45]);
    }

    [Fact]
    public void A_Field_With_Nested_Rules_Should_Be_Rejected()
    {
        var rule = new FilterRule { Field = "Age", Rules = [FilterRule.Condition("Age", "eq", 1)] };

        Should.Throw<SpecificationParseException>(() => rule.ToSpecification<Row>())
            .Message.ShouldBe("The rule for 'Age' has both a field and nested rules.");
    }

    [Fact]
    public void Json_Null_Should_Be_Rejected()
    {
        Should.Throw<SpecificationParseException>(() => Spec.FromJson<Row>("null"))
            .Message.ShouldBe("The filter JSON is null.");
    }
}
