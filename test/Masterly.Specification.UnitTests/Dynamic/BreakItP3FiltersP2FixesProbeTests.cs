using System.Collections.Immutable;
using System.Linq.Expressions;
using Shouldly;

namespace Masterly.Specification.UnitTests;

/// <summary>
/// Break-it pass 3, area filters-p2-fixes. Probes: each test asserts the claimed behaviour.
/// </summary>
public class BreakItP3FiltersP2FixesProbeTests
{
    public enum Level
    {
        None = 0,
        Low = 1,
        Mid = 2,
        High = 3
    }

    public sealed class Item
    {
        public string? Name { get; set; }
        public string? Zip { get; set; }
        public bool IsActive { get; set; }
        public bool? Flag { get; set; }
        public int Age { get; set; }
        public int? Score { get; set; }
        public double Ratio { get; set; }
        public float Small { get; set; }
        public decimal Price { get; set; }
        public object? Payload { get; set; }
        public DateTime? Start { get; set; }
        public DateTime Expires { get; set; }
        public Level Level { get; set; }
        public Level? NLevel { get; set; }
        public List<string>? Tags { get; set; }
        public Item? Parent { get; set; }
        public Guid Id { get; set; }
        public char Grade { get; set; }
    }

    [Fact]
    public void P1_A_Number_With_Leading_Zeros_On_A_Text_Field_Should_Not_Become_Another_Text()
    {
        if (!Spec.TryParse("Zip == 01234", out ISpecification<Item>? spec, out _))
            return;

        spec.IsSatisfiedBy(new Item { Zip = "1234" }).ShouldBeFalse("Zip == 01234 matched '1234'");
        spec.IsSatisfiedBy(new Item { Zip = "01234" }).ShouldBeTrue("Zip == 01234 did not match '01234'");
    }

    [Fact]
    public void P5a_A_Small_Json_Number_Should_Not_Become_Zero()
    {
        ISpecification<Item> spec = Spec.FromJson<Item>("""{"field":"Ratio","operator":"gt","value":1E-30}""");

        spec.IsSatisfiedBy(new Item { Ratio = 1e-31 }).ShouldBeFalse("1e-31 > 1e-30");
    }

    [Fact]
    public void P5b_Json_Round_Trip_Of_A_Small_Double_Should_Keep_Its_Meaning()
    {
        ISpecification<Item> original = Spec.Where<Item>(i => i.Ratio > 1e-30);
        Item tiny = new() { Ratio = 1e-31 };
        original.IsSatisfiedBy(tiny).ShouldBeFalse();

        string json = original.ToJson();
        Spec.FromJson<Item>(json).IsSatisfiedBy(tiny).ShouldBeFalse($"json: {json}");
    }

    [Fact]
    public void P5c_Json_Round_Trip_Of_A_Precise_Small_Double_Should_Keep_Its_Meaning()
    {
        const double value = 1.2345678901234567E-15;
        ISpecification<Item> original = Spec.Where<Item>(i => i.Ratio == value);
        Item item = new() { Ratio = value };
        original.IsSatisfiedBy(item).ShouldBeTrue();

        string json = original.ToJson();
        Spec.FromJson<Item>(json).IsSatisfiedBy(item).ShouldBeTrue($"json: {json}");
    }

    [Fact]
    public void P5d_Text_With_More_Decimals_Than_A_Decimal_Holds_Should_Not_Become_Zero()
    {
        if (!Spec.TryParse("Ratio > 0.000000000000000000000000000001", out ISpecification<Item>? spec, out _))
            return;

        spec.IsSatisfiedBy(new Item { Ratio = 1e-31 }).ShouldBeFalse("1e-31 > 1e-30");
    }

    [Fact]
    public void P5e_Text_Round_Trip_Of_A_Small_Double_Should_Keep_Its_Meaning()
    {
        const double value = 1.2345678901234567E-15;
        ISpecification<Item> original = Spec.Where<Item>(i => i.Ratio == value);
        Item item = new() { Ratio = value };

        string text = original.ToFilterString();
        Spec.Parse<Item>(text).IsSatisfiedBy(item).ShouldBeTrue($"text: {text}");
    }

    [Fact]
    public void P6a_Equality_On_An_Object_Member_Holding_An_Int_Should_Match_Its_Number()
    {
        Item item = new() { Payload = 5 };

        Spec.Parse<Item>("Payload == 5").IsSatisfiedBy(item).ShouldBeTrue("Payload == 5, payload is the int 5");
    }

    [Fact]
    public void P6b_Text_Round_Trip_Of_A_Rule_On_An_Object_Member_Should_Keep_Its_Meaning()
    {
        Item item = new() { Payload = 5 };
        FilterRule rule = FilterRule.Condition("Payload", "eq", 5);
        rule.ToSpecification<Item>().IsSatisfiedBy(item).ShouldBeTrue();

        string text = rule.ToString();
        Spec.Parse<Item>(text).IsSatisfiedBy(item).ShouldBeTrue($"text: {text}");
    }

    [Fact]
    public void P6c_Json_Round_Trip_Of_A_Rule_On_An_Object_Member_Should_Keep_Its_Meaning()
    {
        Item item = new() { Payload = 5 };
        FilterRule rule = FilterRule.Condition("Payload", "eq", 5);

        string json = rule.ToJson();
        Spec.FromJson<Item>(json).IsSatisfiedBy(item).ShouldBeTrue($"json: {json}");
    }

    [Fact]
    public void P7_A_Member_Of_A_Nullable_Value_Should_Round_Trip_Or_Be_Refused()
    {
        ISpecification<Item> original = Spec.Where<Item>(i => i.Start!.Value.Year == 2024);
        Item item = new() { Start = new DateTime(2024, 5, 1) };
        original.IsSatisfiedBy(item).ShouldBeTrue();

        if (!original.TryToFilterRule(out FilterRule? rule))
            return;

        // The rule was produced, so it has to compile back and keep its meaning.
        rule.ToSpecification<Item>().IsSatisfiedBy(item).ShouldBeTrue($"rule: {rule}");
    }

    [Fact]
    public void P8a_An_Immutable_Set_With_Its_Own_Comparer_Should_Keep_Its_Meaning()
    {
        ImmutableHashSet<string> names = ImmutableHashSet.Create(StringComparer.OrdinalIgnoreCase, "ali");
        Item upper = new() { Name = "ALI" };

        ISpecification<Item> original = Spec.Where<Item>(t => names.Contains(t.Name!));
        original.IsSatisfiedBy(upper).ShouldBeTrue();

        if (!original.TryToFilterRule(out FilterRule? rule))
            return;

        rule.ToSpecification<Item>().IsSatisfiedBy(upper).ShouldBeTrue($"rule written: {rule}");
    }

    [Fact]
    public void P8b_Dictionary_Keys_With_Their_Own_Comparer_Should_Keep_Their_Meaning()
    {
        Dictionary<string, int> lookup = new(StringComparer.OrdinalIgnoreCase) { ["ali"] = 1 };
        Item upper = new() { Name = "ALI" };

        ISpecification<Item> original = Spec.Where<Item>(t => lookup.Keys.Contains(t.Name!));
        original.IsSatisfiedBy(upper).ShouldBeTrue();

        if (!original.TryToFilterRule(out FilterRule? rule))
            return;

        rule.ToSpecification<Item>().IsSatisfiedBy(upper).ShouldBeTrue($"rule written: {rule}");
    }

    [Fact]
    public void P8c_An_Immutable_Sorted_Set_With_Its_Own_Comparer_Should_Keep_Its_Meaning()
    {
        ImmutableSortedSet<string> names = ImmutableSortedSet.Create(StringComparer.OrdinalIgnoreCase, "ali");
        Item upper = new() { Name = "ALI" };

        ISpecification<Item> original = Spec.Where<Item>(t => names.Contains(t.Name!));
        original.IsSatisfiedBy(upper).ShouldBeTrue();

        if (!original.TryToFilterRule(out FilterRule? rule))
            return;

        rule.ToSpecification<Item>().IsSatisfiedBy(upper).ShouldBeTrue($"rule written: {rule}");
    }

    public sealed class Account
    {
        public string Name { get; set; } = "";

#pragma warning disable IDE1006, CA1051, CS8981
        public string name = "";
#pragma warning restore IDE1006, CA1051, CS8981
    }

    [Fact]
    public void P15_Nullable_Lifting_Should_Still_Be_Read()
    {
        int? age = 5;
        Level? level = Level.Mid;
        DateTime start = new(2024, 1, 1);

        Spec.Where<Item>(i => i.Age == age).ToFilterString().ShouldBe("Age == 5");
        Spec.Where<Item>(i => i.Level == level).ToFilterString().ShouldBe("Level == 'Mid'");
        Spec.Where<Item>(i => i.NLevel == Level.Mid).ToFilterString().ShouldBe("NLevel == 'Mid'");
        Spec.Where<Item>(i => i.Start > start).ToFilterRule().Operator.ShouldBe("gt");
        Spec.Where<Item>(i => i.Score >= 3).ToFilterString().ShouldBe("Score >= 3");
        Spec.Where<Item>(i => i.Grade == 'A').ToFilterRule().ToSpecification<Item>().IsSatisfiedBy(new Item { Grade = 'A' }).ShouldBeTrue();
    }

    [Fact]
    public void P16_Decimal_Member_Compared_With_A_Captured_Double_Cast()
    {
        double limit = 2.5;
        ISpecification<Item> original = Spec.Where<Item>(i => i.Price > (decimal)limit);

        original.TryToFilterRule(out _).ShouldBeTrue("a cast of a captured value is a value");
    }

    [Theory]
    [InlineData("Start.Value.Year == 2024")]
    [InlineData("Tags.Count > 1")]
    [InlineData("Name.Length > 1")]
    public void P17_Paths_Through_Framework_Types_Should_Round_Trip(string text)
    {
        Item item = new() { Start = new DateTime(2024, 1, 1), Tags = ["a", "b"], Name = "abc" };
        ISpecification<Item> original = Spec.Parse<Item>(text);
        original.IsSatisfiedBy(item).ShouldBeTrue();

        string written = original.ToFilterString();
        Spec.Parse<Item>(written).IsSatisfiedBy(item).ShouldBeTrue($"written: {written}");
    }

    [Fact]
    public void P19_A_Filter_On_An_Object_Member_Should_Be_Writable_Again()
    {
        ISpecification<Item> original = Spec.Parse<Item>("Payload == 'ab'");

        original.ToFilterString().ShouldBe("Payload == 'ab'");
    }

    [Fact]
    public void P20_A_Double_Value_On_A_Decimal_Member_Should_Keep_Its_Meaning_As_Text()
    {
        Item item = new() { Price = 0.1m };
        FilterRule rule = FilterRule.Condition("Price", "eq", 0.1);
        bool original = rule.ToSpecification<Item>().IsSatisfiedBy(item);

        Spec.Parse<Item>(rule.ToString()).IsSatisfiedBy(item).ShouldBe(original, $"text: {rule}; (decimal)0.1 = {(decimal)0.1}");
    }

    [Fact]
    public void P21_Json_Number_Variants_Should_Not_Change_Value()
    {
        Spec.FromJson<Item>("""{"field":"Ratio","operator":"lt","value":1E-30}""").IsSatisfiedBy(new Item { Ratio = 1e-31 })
            .ShouldBeTrue("1e-31 < 1e-30");
    }
}
