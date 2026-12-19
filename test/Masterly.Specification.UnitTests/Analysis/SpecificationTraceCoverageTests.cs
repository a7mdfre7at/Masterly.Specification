using Shouldly;

namespace Masterly.Specification.UnitTests;

public class SpecificationTraceCoverageTests
{
    private enum Tier
    {
        Basic,
        Gold
    }

    private sealed record Address(string City);

    private sealed record Item(string Sku);

    private sealed class Customer
    {
        public int Age { get; init; }
        public bool IsPremium { get; init; }
        public Address? Address { get; init; }

        // A public field rather than a property.
        public int Visits;

        public List<string> Tags { get; init; } = [];
        public List<Item> Items { get; init; } = [];
        public List<object?> Mixed { get; init; } = [];
        public List<object?> Dates { get; init; } = [];

        public int Broken => throw new InvalidOperationException("broken getter");
    }

    private static readonly ISpecification<Customer> Adult = Spec.Where<Customer>(c => c.Age >= 18).Named("Adult");
    private static readonly ISpecification<Customer> Premium = Spec.Where<Customer>(c => c.IsPremium).Named("Premium");

    private static Customer Make(int age, bool premium) => new() { Age = age, IsPremium = premium };

    private static string[] Labels(IEnumerable<SpecificationTrace> traces) => traces.Select(t => t.Node.Label).ToArray();

    [Fact]
    public void Or_Should_Report_The_Satisfied_Children_As_Causes_When_Satisfied()
    {
        var trace = Adult.Or(Premium).Trace(Make(30, false));

        trace.IsSatisfied.ShouldBeTrue();
        Labels(trace.GetCauses()).ShouldBe(["Adult: Age >= 18"]);
        trace.GetFailureReasons().ShouldBeEmpty();
    }

    [Fact]
    public void Or_Should_Report_Every_Child_When_Not_Satisfied()
    {
        var trace = Adult.Or(Premium).Trace(Make(10, false));

        trace.GetFailureReasons().ShouldBe([
            "Adult: Age >= 18 was not satisfied (Age = 10)",
            "Premium: IsPremium was not satisfied (IsPremium = false)"
        ]);
    }

    [Fact]
    public void Nor_Should_Report_The_Satisfied_Children_When_Not_Satisfied()
    {
        var trace = Adult.Nor(Premium).Trace(Make(30, false));

        trace.IsSatisfied.ShouldBeFalse();
        trace.GetFailureReasons().ShouldBe(["Adult: Age >= 18 was satisfied but must not be (Age = 30)"]);
    }

    [Fact]
    public void Nor_Should_Report_Every_Child_When_Satisfied()
    {
        var trace = Adult.Nor(Premium).Trace(Make(10, false));

        trace.IsSatisfied.ShouldBeTrue();
        Labels(trace.GetCauses()).ShouldBe(["Adult: Age >= 18", "Premium: IsPremium"]);
    }

    [Fact]
    public void Nand_Should_Report_The_Failed_Children_When_Satisfied()
    {
        var trace = Adult.Nand(Premium).Trace(Make(30, false));

        trace.IsSatisfied.ShouldBeTrue();
        Labels(trace.GetCauses()).ShouldBe(["Premium: IsPremium"]);
    }

    [Fact]
    public void Nand_Should_Report_Every_Child_When_Not_Satisfied()
    {
        var trace = Adult.Nand(Premium).Trace(Make(30, true));

        trace.GetFailureReasons().ShouldBe([
            "Adult: Age >= 18 was satisfied but must not be (Age = 30)",
            "Premium: IsPremium was satisfied but must not be (IsPremium = true)"
        ]);
    }

    [Fact]
    public void Implies_Should_Report_Both_Children_When_Not_Satisfied()
    {
        var trace = Adult.Implies(Premium).Trace(Make(30, false));

        trace.IsSatisfied.ShouldBeFalse();
        trace.GetFailureReasons().ShouldBe([
            "Adult: Age >= 18 was satisfied but must not be (Age = 30)",
            "Premium: IsPremium was not satisfied (IsPremium = false)"
        ]);
    }

    [Fact]
    public void Implies_Should_Report_Both_Children_When_Both_Hold()
    {
        var trace = Adult.Implies(Premium).Trace(Make(30, true));

        trace.IsSatisfied.ShouldBeTrue();
        Labels(trace.GetCauses()).ShouldBe(["Adult: Age >= 18", "Premium: IsPremium"]);
    }

    [Fact]
    public void Implies_Should_Report_Only_The_Deciding_Children_When_Satisfied_Otherwise()
    {
        var falseAntecedent = Adult.Implies(Premium).Trace(Make(10, false));
        var trueConsequent = Adult.Implies(Premium).Trace(Make(10, true));

        Labels(falseAntecedent.GetCauses()).ShouldBe(["Adult: Age >= 18"]);
        Labels(trueConsequent.GetCauses()).ShouldBe(["Adult: Age >= 18", "Premium: IsPremium"]);
    }

    [Fact]
    public void AndNot_Should_Report_Every_Child_When_Satisfied()
    {
        var trace = Adult.AndNot(Premium).Trace(Make(30, false));

        trace.IsSatisfied.ShouldBeTrue();
        Labels(trace.GetCauses()).ShouldBe(["Adult: Age >= 18", "Premium: IsPremium"]);
    }

    [Fact]
    public void AndNot_Should_Report_The_Children_That_Broke_It_When_Not_Satisfied()
    {
        var trace = Adult.AndNot(Premium).Trace(Make(10, true));

        trace.GetFailureReasons().ShouldBe([
            "Adult: Age >= 18 was not satisfied (Age = 10)",
            "Premium: IsPremium was satisfied but must not be (IsPremium = true)"
        ]);
    }

    [Fact]
    public void Conditional_Should_Report_The_Test_And_The_Branch_Taken()
    {
        var spec = Spec.Where<Customer>(c => c.IsPremium ? c.Age >= 18 : c.Age >= 21);

        var premium = spec.Trace(Make(16, true));
        var regular = spec.Trace(Make(19, false));

        premium.Node.Kind.ShouldBe(SpecificationNodeKind.Conditional);
        premium.Node.Description.ShouldBe("IF / THEN / ELSE");
        premium.GetFailureReasons().ShouldBe([
            "IsPremium was satisfied but must not be (IsPremium = true)",
            "Age >= 18 was not satisfied (Age = 16)"
        ]);
        regular.GetFailureReasons().ShouldBe([
            "IsPremium was not satisfied (IsPremium = false)",
            "Age >= 21 was not satisfied (Age = 19)"
        ]);
    }

    [Fact]
    public void A_Satisfied_Node_With_A_Message_Should_Be_Explained_Through_Its_Children()
    {
        var trace = Adult.And(Premium).WithMessage("Must be a premium adult").Trace(Make(30, true));

        trace.IsSatisfied.ShouldBeTrue();
        Labels(trace.GetCauses()).ShouldBe(["Adult: Age >= 18", "Premium: IsPremium"]);
    }

    [Fact]
    public void A_Condition_That_Throws_Should_Be_Rendered_With_Its_Error()
    {
        var spec = Spec.Where<Customer>(c => c.Broken > 0);

        var trace = spec.Trace(Make(30, true));

        trace.IsSatisfied.ShouldBeFalse();
        trace.HasErrors.ShouldBeTrue();
        trace.Values.ShouldBeEmpty();
        trace.ToString().ShouldBe("[FAIL] Broken > 0  !! InvalidOperationException: broken getter");
        trace.GetFailureReasons().ShouldBe(["Broken > 0 could not be evaluated: broken getter"]);
    }

    [Fact]
    public void A_Condition_That_Reads_No_Member_Should_Be_Described_Without_Values()
    {
        var spec = Spec.Where<Customer>(c => DateTime.UtcNow.Year < 2000);

        var trace = spec.Trace(Make(30, true));

        trace.Values.ShouldBeEmpty();
        trace.GetFailureReasons().ShouldBe(["DateTime.UtcNow.Year < 2000 was not satisfied"]);
    }

    [Fact]
    public void Fields_Should_Be_Read_Into_The_Trace_Values()
    {
        var spec = Spec.Where<Customer>(c => c.Visits > 3);

        var trace = spec.Trace(new Customer { Visits = 2 });

        trace.Values["Visits"].ShouldBe(2);
        trace.ToString().ShouldBe("[FAIL] Visits > 3  (Visits = 2)");
    }

    [Fact]
    public void A_Null_Link_In_A_Member_Path_Should_Be_Reported_As_Null()
    {
        var spec = Spec.Where<Customer>(c => c.Address!.City == "Amman");

        var trace = spec.Trace(new Customer());

        trace.Error.ShouldBeOfType<NullReferenceException>();
        trace.Values["Address.City"].ShouldBeNull();
    }

    [Fact]
    public void Simple_Sequences_Should_Be_Shown_Item_By_Item()
    {
        var spec = Spec.Where<Customer>(c => c.Tags.Contains("vip"));

        var trace = spec.Trace(new Customer { Tags = ["new", "eu"] });

        trace.ToString().ShouldBe("""[FAIL] Tags.Contains("vip")  (Tags = ["new", "eu"])""");
    }

    [Fact]
    public void Sequences_Of_Objects_Should_Be_Shown_As_A_Count()
    {
        var spec = Spec.Where<Customer>(c => c.Items.Count > 5);
        var direct = Spec.Where<Customer>(c => c.Items != null);

        var trace = direct.Trace(new Customer { Items = [new Item("a"), new Item("b")] });

        trace.ToString().ShouldBe("[PASS] Items != null  (Items = 2 item(s))");
        spec.Trace(new Customer()).Values["Items.Count"].ShouldBe(0);
    }

    [Fact]
    public void Sequences_Of_Values_Of_Every_Simple_Type_Should_Be_Shown_Item_By_Item()
    {
        var guid = Guid.Parse("8c1f2a4e-0000-0000-0000-000000000001");
        var spec = Spec.Where<Customer>(c => c.Mixed != null && c.Dates != null);
        var customer = new Customer
        {
            Mixed = [null, 1, Tier.Gold, "a", 2.5m, guid],
            Dates =
            [
                new DateTime(2024, 1, 2),
                new DateTimeOffset(2024, 1, 2, 3, 4, 5, TimeSpan.Zero),
                new DateOnly(2024, 1, 2),
                new TimeOnly(3, 4, 5),
                TimeSpan.FromHours(1)
            ]
        };

        var trace = spec.Trace(customer);

        trace.Children[0].ToString().ShouldBe(
            """[PASS] Mixed != null  (Mixed = [null, 1, Tier.Gold, "a", 2.5, 8c1f2a4e-0000-0000-0000-000000000001])""");
        trace.Children[1].ToString().ShouldBe(
            "[PASS] Dates != null  (Dates = [2024-01-02, 2024-01-02T03:04:05+00:00, 2024-01-02, 03:04:05, 01:00:00])");
    }

    [Fact]
    public void ToString_Should_Mark_Passing_And_Failing_Nodes()
    {
        var trace = Adult.And(Premium).Trace(Make(30, false));

        trace.ToString().ShouldBe(
            """
            [FAIL] AND
            |-- [PASS] Adult: Age >= 18  (Age = 30)
            `-- [FAIL] Premium: IsPremium  (IsPremium = false)
            """.ReplaceLineEndings());
    }
}
