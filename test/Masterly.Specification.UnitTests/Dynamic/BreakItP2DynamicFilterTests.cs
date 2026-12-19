using System.Diagnostics;
using System.Text;
using Shouldly;

namespace Masterly.Specification.UnitTests;

/// <summary>
/// Break-it pass 2, area dynamic-filters. Every test here is expected to FAIL on caaf004.
/// </summary>
public class BreakItP2DynamicFilterTests
{
    private enum Level
    {
        None = 0,
        Low = 1,
        High = 2
    }

    private sealed class Person
    {
        public string? Name { get; init; }
        public string? Nick { get; init; }
        public bool Flag { get; init; }
        public bool Other { get; init; }
        public int Age { get; init; }
        public decimal Price { get; init; }
        public float Weight { get; init; }
        public Level Level { get; init; }
    }

    private sealed class Account
    {
        public string Name { get; init; } = "";

        // Readable only from inside the class: the getter is private.
        public string PasswordHash { private get; init; } = "";

        // Readable only from inside the assembly that declares it.
        public string ApiKey { internal get; init; } = "";

        public bool Check(string candidate) => candidate == PasswordHash;
    }

    // ---------------------------------------------------------------------------------------------
    // 1. Round trip drops a null guard in front of a NEGATED string test.
    // ---------------------------------------------------------------------------------------------

    [Fact]
    public void BI2_1a_Text_Round_Trip_Should_Keep_The_Null_Guard_Before_A_Negated_String_Test()
    {
        const string text = "Name is not null and Name not contains 'x'";
        Person nameless = new() { Name = null };

        ISpecification<Person> original = Spec.Parse<Person>(text);
        original.IsSatisfiedBy(nameless).ShouldBeFalse("the original filter requires a name");

        string written = original.ToFilterString();
        ISpecification<Person> reparsed = Spec.Parse<Person>(written);

        reparsed.IsSatisfiedBy(nameless).ShouldBeFalse($"round trip wrote: {written}");
    }

    [Fact]
    public void BI2_1b_Lambda_Round_Trip_Should_Keep_The_Null_Guard_Before_A_Negated_String_Test()
    {
        Person nameless = new() { Name = null };

        ISpecification<Person> original = Spec.Where<Person>(p => p.Name != null && !p.Name.StartsWith("x"));
        original.IsSatisfiedBy(nameless).ShouldBeFalse();

        string json = original.ToJson();
        ISpecification<Person> reparsed = Spec.FromJson<Person>(json);

        reparsed.IsSatisfiedBy(nameless).ShouldBeFalse($"round trip wrote: {json}");
    }

    // ---------------------------------------------------------------------------------------------
    // 2. Decompiling a parsed filter takes time exponential in its nesting depth.
    // ---------------------------------------------------------------------------------------------

    private static string Nested(int depth)
    {
        StringBuilder text = new();
        for (int i = 0; i < depth; i++)
            text.Append("Name is not null and (Flag or ");
        text.Append("Other");
        text.Append(')', depth);
        return text.ToString();
    }

    [Fact]
    public void BI2_2_Writing_A_Parsed_Filter_Back_Should_Not_Take_Exponential_Time()
    {
        // Warm up.
        Spec.Parse<Person>(Nested(2)).ToFilterString();

        List<string> timings = [];
        long last = 0;
        foreach (int depth in new[] { 14, 16, 18, 20, 22 })
        {
            string text = Nested(depth);
            ISpecification<Person> specification = Spec.Parse<Person>(text);

            Stopwatch watch = Stopwatch.StartNew();
            specification.ToFilterString();
            watch.Stop();

            last = watch.ElapsedMilliseconds;
            timings.Add($"depth {depth} ({text.Length} chars): {last} ms");
        }

        // The parser accepts depth 64. A filter of depth 22 is 700 characters.
        last.ShouldBeLessThan(500, string.Join("; ", timings));
    }

    // ---------------------------------------------------------------------------------------------
    // 4. A property whose getter is not public can be read through a filter.
    // ---------------------------------------------------------------------------------------------

    [Theory]
    [InlineData("PasswordHash startswith 's3'")]
    [InlineData("ApiKey == 'key-1'")]
    public void BI2_4_A_Property_With_A_Non_Public_Getter_Should_Not_Be_Filterable(string filter)
    {
        Account account = new() { Name = "ali", PasswordHash = "s3cret", ApiKey = "key-1" };

        bool parsed = Spec.TryParse(filter, out ISpecification<Account>? specification, out string? error);

        string leaked = parsed ? $"matched={specification!.IsSatisfiedBy(account)}" : "";
        parsed.ShouldBeFalse($"the filter was accepted and evaluated against the hidden value: {leaked}");
        error.ShouldNotBeNull();
    }

    // ---------------------------------------------------------------------------------------------
    // 5. FilterRule.ToString() loses the parentheses of a group nested in a one-element group.
    // ---------------------------------------------------------------------------------------------

    [Fact]
    public void BI2_5_Json_To_Text_Should_Keep_The_Grouping_Of_A_Single_Rule_Group()
    {
        // (Flag or Other) and Age > 100, with the OR wrapped in a group of one.
        const string json = """
            {"logic":"and","rules":[
                {"logic":"or","rules":[
                    {"logic":"or","rules":[{"field":"Flag","value":true},{"field":"Other","value":true}]}
                ]},
                {"field":"Age","operator":"gt","value":100}
            ]}
            """;

        Person flagged = new() { Flag = true, Other = false, Age = 5 };

        FilterRule rule = FilterRule.FromJson(json);
        rule.ToSpecification<Person>().IsSatisfiedBy(flagged).ShouldBeFalse("Age is not above 100");

        string text = rule.ToString();
        Spec.Parse<Person>(text).IsSatisfiedBy(flagged).ShouldBeFalse($"text written: {text}");
    }

    // ---------------------------------------------------------------------------------------------
    // 6. The decompiler strips value-changing conversions.
    // ---------------------------------------------------------------------------------------------

    [Fact]
    public void BI2_6a_An_Explicit_Narrowing_Cast_Should_Not_Be_Dropped_Silently()
    {
        Person item = new() { Price = 5.5m };

        ISpecification<Person> original = Spec.Where<Person>(p => (int)p.Price == 5);
        original.IsSatisfiedBy(item).ShouldBeTrue();

        // Either refuse (NotSupportedException) or keep the meaning.
        if (!original.TryToFilterRule(out FilterRule? rule))
            return;

        rule.ToSpecification<Person>().IsSatisfiedBy(item).ShouldBeTrue($"rule written: {rule}");
    }

    [Fact]
    public void BI2_6b_A_Float_Member_Compared_With_A_Double_Should_Keep_Its_Meaning()
    {
        Person item = new() { Weight = 0.1f };

        // (double)0.1f is 0.10000000149011612, which is greater than 0.1.
        ISpecification<Person> original = Spec.Where<Person>(p => p.Weight > 0.1);
        original.IsSatisfiedBy(item).ShouldBeTrue();

        if (!original.TryToFilterRule(out FilterRule? rule))
            return;

        rule.ToSpecification<Person>().IsSatisfiedBy(item).ShouldBeTrue($"rule written: {rule}");
    }

    // ---------------------------------------------------------------------------------------------
    // 7. A number that is not a member of the enum is rounded or truncated into one.
    // ---------------------------------------------------------------------------------------------

    [Theory]
    [InlineData("Level == 1.5")]
    [InlineData("Level == 4294967298")]
    [InlineData("Level in (1.5)")]
    public void BI2_7_A_Number_That_Is_Not_An_Enum_Value_Should_Not_Match_A_Different_Member(string filter)
    {
        Person high = new() { Level = Level.High };

        bool parsed = Spec.TryParse(filter, out ISpecification<Person>? specification, out _);

        // A parse error is fine; matching Level.High (2) is not.
        if (parsed)
            specification!.IsSatisfiedBy(high).ShouldBeFalse($"'{filter}' matched Level.High");
    }

    // ---------------------------------------------------------------------------------------------
    // 8. With NullSafeNavigation, FilterRule.Parse(text).ToString() changes which objects match.
    // ---------------------------------------------------------------------------------------------

    private sealed class Place
    {
        public string? City { get; init; }
    }

    private sealed class Visitor
    {
        public Place? Home { get; init; }
        public object? Payload { get; init; }
        public decimal Price { get; init; }
        public double Ratio { get; init; }
    }

    [Theory]
    [InlineData("not (Home.City == 'Amman')")]
    [InlineData("not (Home.City != 'Amman')")]
    public void BI2_8_Rewriting_Filter_Text_Should_Keep_Its_Meaning_With_Null_Safe_Navigation(string text)
    {
        SpecificationParseOptions options = new() { NullSafeNavigation = true };
        Visitor homeless = new() { Home = null };

        bool original = Spec.Parse<Visitor>(text, options).IsSatisfiedBy(homeless);

        string rewritten = FilterRule.Parse(text).ToString();
        bool afterwards = Spec.Parse<Visitor>(rewritten, options).IsSatisfiedBy(homeless);

        afterwards.ShouldBe(original, $"'{text}' was rewritten as '{rewritten}'");
    }

    // ---------------------------------------------------------------------------------------------
    // 9. Equality on a member typed as object compares references, so it never matches.
    // ---------------------------------------------------------------------------------------------

    [Fact]
    public void BI2_9_Equality_On_An_Object_Member_Should_Compare_Values()
    {
        // Built at run time so that it is not the interned literal.
        Visitor visitor = new() { Payload = new string('a', 1) + "b" };

        Spec.Parse<Visitor>("Payload == 'ab'").IsSatisfiedBy(visitor).ShouldBeTrue("Payload == 'ab'");
    }

    [Fact]
    public void BI2_9b_Inequality_On_An_Object_Member_Should_Compare_Values()
    {
        Visitor visitor = new() { Payload = new string('a', 1) + "b" };

        Spec.FromJson<Visitor>("""{"field":"Payload","operator":"ne","value":"ab"}""").IsSatisfiedBy(visitor)
            .ShouldBeFalse("Payload != 'ab' matched an object whose payload is \"ab\"");
    }

    // ---------------------------------------------------------------------------------------------
    // 10. A decimal comma in a quoted number is read as a thousands separator.
    // ---------------------------------------------------------------------------------------------

    [Theory]
    [InlineData("Price == '1,5'")]
    [InlineData("Ratio == '1,5'")]
    public void BI2_10_A_Number_With_A_Comma_Should_Not_Silently_Become_Another_Number(string filter)
    {
        Visitor fifteen = new() { Price = 15m, Ratio = 15d };

        bool parsed = Spec.TryParse(filter, out ISpecification<Visitor>? specification, out _);

        if (parsed)
            specification!.IsSatisfiedBy(fifteen).ShouldBeFalse($"'{filter}' matched 15");
    }

    // ---------------------------------------------------------------------------------------------
    // 12. With NullSafeNavigation, a long path over a self-referencing type costs quadratic time.
    // ---------------------------------------------------------------------------------------------

    private sealed class Tree
    {
        public Tree? Parent { get; init; }
        public bool Flag { get; init; }
        public string? Name { get; init; }
        public DateTime Expires { get; init; }
        public List<string> Tags { get; init; } = [];
    }

    // BI-2.21 is closed by BI-2.1's path limit (FilterCompiler.MaxPathSegments = 32): a longer path is
    // refused before any guard is built, and the longest accepted path stays cheap with NullSafeNavigation.
    // These two tests replace the attacker's 250-2,000-segment timing test, as decided at the pass-2 merge gate.

    [Fact]
    public void BI2_12a_A_Path_Longer_Than_The_Limit_Should_Be_Refused_Quickly_With_Null_Safe_Navigation()
    {
        SpecificationParseOptions options = new() { NullSafeNavigation = true };
        string text = string.Concat(Enumerable.Repeat("Parent.", 32)) + "Flag";

        Stopwatch watch = Stopwatch.StartNew();
        Should.Throw<SpecificationParseException>(() => Spec.Parse<Tree>(text, options));
        Spec.TryParse<Tree>(text, out _, out string? error, options).ShouldBeFalse();
        error.ShouldNotBeNull();

        watch.ElapsedMilliseconds.ShouldBeLessThan(1500);
    }

    [Fact]
    public void BI2_12b_The_Longest_Accepted_Path_Should_Be_Cheap_With_Null_Safe_Navigation()
    {
        SpecificationParseOptions options = new() { NullSafeNavigation = true };
        Tree leaf = new() { Flag = true };
        Spec.Parse<Tree>("Parent.Flag", options).IsSatisfiedBy(leaf);
        string text = string.Concat(Enumerable.Repeat("Parent.", 31)) + "Flag";

        Stopwatch watch = Stopwatch.StartNew();
        ISpecification<Tree> specification = Spec.Parse<Tree>(text, options);
        specification.IsSatisfiedBy(leaf).ShouldBeFalse();

        watch.ElapsedMilliseconds.ShouldBeLessThan(1500);
    }

    // ---------------------------------------------------------------------------------------------
    // 6 (more instances). A collection's comparer and a moving clock are lost on the way to a rule.
    // ---------------------------------------------------------------------------------------------

    [Fact]
    public void BI2_6c_A_Set_With_Its_Own_Comparer_Should_Keep_Its_Meaning()
    {
        HashSet<string> names = new(StringComparer.OrdinalIgnoreCase) { "ali" };
        Tree upper = new() { Name = "ALI" };

        ISpecification<Tree> original = Spec.Where<Tree>(t => names.Contains(t.Name!));
        original.IsSatisfiedBy(upper).ShouldBeTrue();

        if (!original.TryToFilterRule(out FilterRule? rule))
            return;

        rule.ToSpecification<Tree>().IsSatisfiedBy(upper).ShouldBeTrue($"rule written: {rule}");
    }

    private sealed class Clock(DateTimeOffset now) : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = now;

        public override DateTimeOffset GetUtcNow() => Now;
    }

    [Fact]
    public void BI2_6d_A_Relative_Time_Test_Should_Not_Be_Stored_As_A_Fixed_Instant()
    {
        Clock clock = new(new DateTimeOffset(2024, 1, 1, 0, 0, 0, TimeSpan.Zero));
        Tree item = new() { Expires = new DateTime(2024, 6, 1, 0, 0, 0, DateTimeKind.Utc) };

        ISpecification<Tree> expired = Temporal<Tree>.For(t => t.Expires, clock).InThePast();

        // Stored in January...
        if (!expired.TryToFilterRule(out FilterRule? stored))
            return;

        // ...and used in December.
        clock.Now = new DateTimeOffset(2024, 12, 1, 0, 0, 0, TimeSpan.Zero);
        expired.IsSatisfiedBy(item).ShouldBeTrue("the item expired in June");

        stored.ToSpecification<Tree>().IsSatisfiedBy(item).ShouldBeTrue($"rule stored: {stored}");
    }
}
