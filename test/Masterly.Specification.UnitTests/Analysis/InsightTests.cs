using System.Linq.Expressions;
using Shouldly;

namespace Masterly.Specification.UnitTests;

public class InsightTests
{
    private enum Tier
    {
        Standard,
        Gold
    }

    private record Address(string City);

    private record Customer(string Name, int Age, long Balance, string Location, Tier Tier = Tier.Standard,
        Address? Address = null, int? Score = null);

    private class AdultSpecification : Specification<Customer>
    {
        public override Expression<Func<Customer, bool>> ToExpression() => c => c.Age >= 18;
    }

    private static readonly ISpecification<Customer> Adult = Spec.Where<Customer>(c => c.Age >= 18).Named("Adult");
    private static readonly ISpecification<Customer> Premium = Spec.Where<Customer>(c => c.Balance >= 100000).Named("Premium");
    private static readonly ISpecification<Customer> Local = Spec.Where<Customer>(c => c.Location == "Amman");

    private static readonly Customer Teen = new("Teen", 16, 5000, "Zarqa");
    private static readonly Customer RichLocal = new("Rich", 40, 500000, "Amman");

    [Fact]
    public void Named_Should_Not_Change_What_The_Specification_Matches()
    {
        Adult.IsSatisfiedBy(RichLocal).ShouldBeTrue();
        Adult.IsSatisfiedBy(Teen).ShouldBeFalse();
        new[] { Teen, RichLocal }.AsQueryable().Where(Adult.ToExpression()).ShouldBe([RichLocal]);
    }

    [Fact]
    public void Named_WithMessage_And_WithCode_Should_Accumulate_Metadata()
    {
        NamedSpecification<Customer> spec = Spec.Where<Customer>(c => c.Age >= 18)
            .Named("Adult")
            .WithMessage("Customer must be an adult")
            .WithCode("AGE-001");

        spec.Name.ShouldBe("Adult");
        spec.Message.ShouldBe("Customer must be an adult");
        spec.Code.ShouldBe("AGE-001");
        spec.Inner.ShouldBeOfType<ExpressionSpecification<Customer>>();
    }

    [Fact]
    public void ToTree_Should_Keep_Names_And_Flatten_Chained_Ands()
    {
        SpecificationNode tree = Adult.And(Premium).And(Local).ToTree();

        tree.Kind.ShouldBe(SpecificationNodeKind.And);
        tree.Children.Select(c => c.Label).ShouldBe(
        [
            "Adult: Age >= 18",
            "Premium: Balance >= 100000",
            "Location == \"Amman\""
        ]);
    }

    [Fact]
    public void ToTree_Should_Decompose_A_Plain_Lambda_Into_Its_Conditions()
    {
        SpecificationNode tree = Spec.Where<Customer>(c => c.Age >= 18 && (c.Balance > 10 || !(c.Location == "Amman"))).ToTree();

        tree.Kind.ShouldBe(SpecificationNodeKind.And);
        tree.Children[0].Description.ShouldBe("Age >= 18");
        tree.Children[1].Kind.ShouldBe(SpecificationNodeKind.Or);
        tree.Children[1].Children[1].Kind.ShouldBe(SpecificationNodeKind.Not);
        tree.Leaves().Count().ShouldBe(3);
    }

    [Fact]
    public void ToTree_Should_Name_User_Defined_Specification_Classes()
    {
        SpecificationNode tree = new AdultSpecification().ToTree();

        tree.Name.ShouldBe("AdultSpecification");
        tree.Description.ShouldBe("Age >= 18");
    }

    [Fact]
    public void ToTree_Should_Show_Captured_Variables_As_Values()
    {
        int minimumAge = 21;
        string city = "Amman";

        SpecificationNode tree = Spec.Where<Customer>(c => c.Age >= minimumAge && c.Location == city).ToTree();

        tree.Children.Select(c => c.Description).ShouldBe(["Age >= 21", "Location == \"Amman\""]);
    }

    [Fact]
    public void ToTree_Should_Render_Enum_Comparisons_By_Name()
    {
        SpecificationNode tree = Spec.Where<Customer>(c => c.Tier == Tier.Gold).ToTree();

        tree.Description.ShouldBe("Tier == Tier.Gold");
    }

    [Fact]
    public void ToTree_Should_Represent_Cardinality_And_Advanced_Operators()
    {
        Specifications.AtLeast(2, Adult, Premium, Local).ToTree().Label.ShouldBe("AT LEAST 2");
        Adult.Xor(Premium).ToTree().Kind.ShouldBe(SpecificationNodeKind.Xor);
        Adult.Implies(Premium).ToTree().Kind.ShouldBe(SpecificationNodeKind.Implies);
        Adult.Not().ToTree().Kind.ShouldBe(SpecificationNodeKind.Not);
    }

    [Fact]
    public void ToTree_Should_See_Through_Caching_Wrappers()
    {
        SpecificationNode tree = Adult.And(Premium).Cached().ToTree();

        tree.Kind.ShouldBe(SpecificationNodeKind.And);
        tree.Children.Select(c => c.Name).ShouldBe(["Adult", "Premium"]);
    }

    [Fact]
    public void Describe_Should_Use_Names_And_Parenthesise_Nested_Operators()
    {
        Adult.And(Premium.Or(Local)).Describe().ShouldBe("""Adult AND (Premium OR Location == "Amman")""");
        Adult.Not().Describe().ShouldBe("NOT Adult");
        Specifications.Exactly(1, Adult, Premium).Describe().ShouldBe("EXACTLY 1 OF (Adult, Premium)");
    }

    [Fact]
    public void Describe_Should_Expand_The_Root_Even_When_It_Is_Named()
    {
        Adult.Describe().ShouldBe("Age >= 18");
    }

    [Fact]
    public void ToTreeString_Should_Render_An_Indented_Tree()
    {
        string text = Adult.And(Premium.Or(Local)).ToTreeString();

        text.ShouldBe(string.Join(Environment.NewLine,
            "AND",
            "|-- Adult: Age >= 18",
            "`-- OR",
            "    |-- Premium: Balance >= 100000",
            "    `-- Location == \"Amman\""));
    }

    [Fact]
    public void ToMermaid_Should_Emit_A_Flowchart_With_Escaped_Labels()
    {
        string mermaid = Adult.And(Local).ToMermaid();

        mermaid.ShouldStartWith("flowchart TD");
        mermaid.ShouldContain("""n0{{"AND"}}""");
        mermaid.ShouldContain("""n1["Adult: Age #gt;= 18"]""");
        mermaid.ShouldContain("""n2["Location == #quot;Amman#quot;"]""");
        mermaid.ShouldContain("n0 --> n1");
        mermaid.ShouldContain("n0 --> n2");
    }

    [Fact]
    public void Trace_Should_Report_Outcome_And_Values_For_Every_Node()
    {
        SpecificationTrace trace = Adult.And(Premium.Or(Local)).Trace(Teen);

        trace.IsSatisfied.ShouldBeFalse();
        trace.Children[0].IsSatisfied.ShouldBeFalse();
        trace.Children[0].Values["Age"].ShouldBe(16);
        trace.Children[1].IsSatisfied.ShouldBeFalse();
        trace.Children[1].Children[1].Values["Location"].ShouldBe("Zarqa");
    }

    [Fact]
    public void Trace_Should_Agree_With_IsSatisfiedBy_For_Every_Operator()
    {
        ISpecification<Customer>[] specs =
        [
            Adult.And(Premium), Adult.Or(Premium), Adult.Not(), Adult.Xor(Premium), Adult.Implies(Premium),
            Adult.Iff(Premium), Adult.Nand(Premium), Adult.Nor(Premium), Adult.AndNot(Premium),
            Specifications.Exactly(2, Adult, Premium, Local), Specifications.AtLeast(2, Adult, Premium, Local),
            Specifications.AtMost(1, Adult, Premium, Local), Specifications.NoneOf(Adult, Local),
            new ConditionalSpecification<Customer>(c => c.Age > 30, Premium, Local)
        ];
        Customer[] customers =
        [
            Teen, RichLocal, new("PoorAdult", 30, 10, "Irbid"), new("RichTeen", 15, 900000, "Amman"),
            new("OldPoorLocal", 70, 5, "Amman")
        ];

        foreach (ISpecification<Customer> spec in specs)
        {
            foreach (Customer customer in customers)
                spec.Trace(customer).IsSatisfied.ShouldBe(spec.IsSatisfiedBy(customer), spec.Describe() + " for " + customer.Name);
        }
    }

    [Fact]
    public void Trace_Should_Render_A_Pass_Fail_Tree()
    {
        string text = Adult.And(Premium.Or(Local)).Trace(Teen).ToString();

        text.ShouldBe(string.Join(Environment.NewLine,
            "[FAIL] AND",
            "|-- [FAIL] Adult: Age >= 18  (Age = 16)",
            "`-- [FAIL] OR",
            "    |-- [FAIL] Premium: Balance >= 100000  (Balance = 5000)",
            """    `-- [FAIL] Location == "Amman"  (Location = "Zarqa")"""));
    }

    [Fact]
    public void Trace_Causes_Should_Only_Blame_The_Conditions_That_Decided_The_Outcome()
    {
        Customer poorAdult = new("PoorAdult", 30, 10, "Irbid");

        SpecificationTrace trace = Adult.And(Premium).And(Local.Not()).Trace(poorAdult);

        trace.GetCauses().Select(c => c.Node.Label).ShouldBe(["Premium: Balance >= 100000"]);
        trace.GetFailureReasons().ShouldBe(["Premium: Balance >= 100000 was not satisfied (Balance = 10)"]);
    }

    [Fact]
    public void Trace_Failure_Reasons_Should_Explain_A_Violated_Negation()
    {
        SpecificationTrace trace = Adult.And(Local.Not()).Trace(RichLocal);

        trace.GetFailureReasons().ShouldBe(["""Location == "Amman" was satisfied but must not be (Location = "Amman")"""]);
    }

    [Fact]
    public void Trace_Failure_Reasons_Should_Prefer_The_Attached_Message()
    {
        ISpecification<Customer> spec = Adult.WithMessage("Customer must be 18 or older").And(Premium);

        spec.Trace(Teen).GetFailureReasons().ShouldBe(
        [
            "Customer must be 18 or older (Age = 16)",
            "Premium: Balance >= 100000 was not satisfied (Balance = 5000)"
        ]);
    }

    [Fact]
    public void Trace_Failure_Reasons_Should_Be_Empty_When_Satisfied()
    {
        Adult.And(Premium).Trace(RichLocal).GetFailureReasons().ShouldBeEmpty();
    }

    [Fact]
    public void Trace_Should_Read_Nested_And_Nullable_Members()
    {
        Customer customer = new("Nested", 30, 10, "Irbid", Address: new Address("Aqaba"), Score: 7);
        ISpecification<Customer> spec = Spec.Where<Customer>(c => c.Address!.City == "Amman" || c.Score!.Value > 9);

        SpecificationTrace trace = spec.Trace(customer);

        trace.Children[0].Values["Address.City"].ShouldBe("Aqaba");
        trace.Children[1].Values["Score"].ShouldBe(7);
    }

    [Fact]
    public void Trace_Should_Record_A_Throwing_Condition_Instead_Of_Throwing()
    {
        Customer noAddress = new("NoAddress", 30, 10, "Irbid");
        ISpecification<Customer> spec = Adult.And(Spec.Where<Customer>(c => c.Address!.City == "Amman"));

        SpecificationTrace trace = spec.Trace(noAddress);

        trace.IsSatisfied.ShouldBeFalse();
        trace.HasErrors.ShouldBeTrue();
        trace.Children[1].Error.ShouldBeOfType<NullReferenceException>();
        trace.GetFailureReasons().Single().ShouldStartWith("""Address.City == "Amman" could not be evaluated""");
    }

    [Fact]
    public void Trace_ToMermaid_Should_Colour_Nodes_By_Outcome()
    {
        string mermaid = Adult.Or(Premium).Trace(new Customer("PoorAdult", 30, 10, "Irbid")).ToMermaid();

        mermaid.ShouldContain("class n0,n1 pass");
        mermaid.ShouldContain("class n2 fail");
    }

    [Fact]
    public void Analyze_Should_Detect_A_Contradiction()
    {
        ISpecification<Customer> minor = Spec.Where<Customer>(c => c.Age < 18);

        SpecificationAnalysis analysis = Adult.And(minor).Analyze();

        analysis.IsContradiction.ShouldBeTrue();
        analysis.IsTautology.ShouldBeFalse();
        analysis.Conditions.ShouldBe(["Age >= 18"]);
    }

    [Fact]
    public void Analyze_Should_Detect_A_Tautology()
    {
        SpecificationAnalysis analysis = Adult.Or(Adult.Not()).Analyze();

        analysis.IsTautology.ShouldBeTrue();
        analysis.IsContingent.ShouldBeFalse();
    }

    [Fact]
    public void Analyze_Should_Report_Redundant_Conditions()
    {
        // Adult OR (Adult AND Premium) is just Adult.
        SpecificationAnalysis analysis = Adult.Or(Adult.And(Premium)).Analyze();

        analysis.IsContingent.ShouldBeTrue();
        analysis.RedundantConditions.ShouldBe(["Balance >= 100000"]);
    }

    [Fact]
    public void Analyze_Should_Produce_A_Truth_Table()
    {
        SpecificationAnalysis analysis = Adult.And(Premium).Analyze();

        analysis.TruthTable.Count.ShouldBe(4);
        analysis.SatisfyingAssignments.ShouldBe(1);
        analysis.TruthTable[0].Values.ShouldBe([true, true]);
        analysis.TruthTable[0].Result.ShouldBeTrue();
        analysis.TruthTable[3].Result.ShouldBeFalse();
        analysis.ToTruthTableString().ShouldContain("C1 = Age >= 18");
    }

    [Fact]
    public void Analyze_Should_Reject_Too_Many_Conditions()
    {
        ISpecification<Customer> spec = Specifications.AnyOf(
            Enumerable.Range(0, 17).Select(i => Spec.Where<Customer>(c => c.Age == i)));

        Should.Throw<NotSupportedException>(() => spec.Analyze());
    }

    [Fact]
    public void IsEquivalentTo_Should_Prove_De_Morgan()
    {
        ISpecification<Customer> left = Adult.And(Premium).Not();
        ISpecification<Customer> right = Adult.Not().Or(Premium.Not());

        left.IsEquivalentTo(right).ShouldBeTrue();
        left.IsEquivalentTo(Adult.Not().And(Premium.Not())).ShouldBeFalse();
    }

    [Fact]
    public void IsEquivalentTo_Should_Match_Operator_Classes_With_Their_Definitions()
    {
        Adult.Implies(Premium).IsEquivalentTo(Adult.Not().Or(Premium)).ShouldBeTrue();
        Adult.Xor(Premium).IsEquivalentTo(Adult.Iff(Premium).Not()).ShouldBeTrue();
        Adult.Nor(Premium).IsEquivalentTo(Specifications.NoneOf(Adult, Premium)).ShouldBeTrue();
        Specifications.AtLeast(1, Adult, Premium).IsEquivalentTo(Adult.Or(Premium)).ShouldBeTrue();
    }

    [Fact]
    public void IsEquivalentTo_Should_Treat_Independently_Written_Equal_Conditions_As_One()
    {
        int threshold = 18;
        ISpecification<Customer> first = Spec.Where<Customer>(c => c.Age >= 18 && c.Location == "Amman");
        ISpecification<Customer> second = Spec.Where<Customer>(x => x.Location == "Amman" && x.Age >= threshold);

        first.IsEquivalentTo(second).ShouldBeTrue();
    }

    [Fact]
    public void Entails_And_IsMutuallyExclusiveWith_Should_Reason_About_Two_Specifications()
    {
        Adult.And(Premium).Entails(Adult).ShouldBeTrue();
        Adult.Entails(Adult.And(Premium)).ShouldBeFalse();
        Adult.IsMutuallyExclusiveWith(Spec.Where<Customer>(c => c.Age < 18)).ShouldBeTrue();
        Adult.IsMutuallyExclusiveWith(Premium).ShouldBeFalse();
    }

    [Fact]
    public void Simplify_Should_Remove_Constant_Branches()
    {
        ISpecification<Customer> spec = Spec.Any<Customer>().And(Adult).And(Spec.None<Customer>().Or(Premium));

        spec.Simplify().Describe().ShouldBe("Age >= 18 AND Balance >= 100000");
    }

    [Fact]
    public void Simplify_Should_Collapse_To_A_Constant_When_The_Outcome_Is_Fixed()
    {
        Adult.And(Spec.None<Customer>()).Simplify().Describe().ShouldBe("false");
        Adult.Or(Spec.Any<Customer>()).Simplify().Describe().ShouldBe("true");
        Adult.And(Adult.Not()).Simplify().Describe().ShouldBe("false");
    }

    [Fact]
    public void Simplify_Should_Remove_Double_Negation_And_Invert_Comparisons()
    {
        Adult.Not().Not().Simplify().Describe().ShouldBe("Age >= 18");
        Adult.Not().Simplify().Describe().ShouldBe("Age < 18");
        Local.Not().Simplify().Describe().ShouldBe("Location != \"Amman\"");
    }

    [Fact]
    public void Simplify_Should_Not_Invert_Nullable_Ordering_Comparisons()
    {
        ISpecification<Customer> spec = Spec.Where<Customer>(c => c.Score > 5).Not();
        Customer noScore = new("NoScore", 30, 10, "Irbid");

        ISpecification<Customer> simplified = spec.Simplify();

        // null > 5 is false, so its negation is true; "Score <= 5" would be false.
        simplified.IsSatisfiedBy(noScore).ShouldBeTrue();
        simplified.Describe().ShouldBe("NOT Score > 5");
    }

    [Fact]
    public void Simplify_Should_Remove_Duplicates_And_Absorbed_Terms()
    {
        Adult.And(Premium).And(Adult).Simplify().Describe().ShouldBe("Age >= 18 AND Balance >= 100000");
        Adult.Or(Adult.And(Premium)).Simplify().Describe().ShouldBe("Age >= 18");
        Adult.And(Adult.Or(Premium)).Simplify().Describe().ShouldBe("Age >= 18");
    }

    [Fact]
    public void Simplify_Should_Preserve_Meaning()
    {
        ISpecification<Customer> spec = Adult.Xor(Premium).And(Spec.Any<Customer>()).Or(Local.Not().Not().And(Adult.Implies(Premium)));
        ISpecification<Customer> simplified = spec.Simplify();
        Customer[] customers =
        [
            Teen, RichLocal, new("PoorAdult", 30, 10, "Irbid"), new("RichTeen", 15, 900000, "Amman"),
            new("OldPoorLocal", 70, 5, "Amman")
        ];

        foreach (Customer customer in customers)
            simplified.IsSatisfiedBy(customer).ShouldBe(spec.IsSatisfiedBy(customer), customer.Name);
    }

    [Fact]
    public void IsStructurallyEqualTo_Should_Ignore_Parameter_Names_And_Compare_Captures_By_Value()
    {
        int first = 18;
        int second = 18;
        int other = 21;

        Spec.Where<Customer>(c => c.Age >= first).IsStructurallyEqualTo(Spec.Where<Customer>(x => x.Age >= second)).ShouldBeTrue();
        Spec.Where<Customer>(c => c.Age >= first).IsStructurallyEqualTo(Spec.Where<Customer>(c => c.Age >= other)).ShouldBeFalse();
        Spec.Where<Customer>(c => c.Age >= first).IsStructurallyEqualTo(Spec.Where<Customer>(c => c.Age > first)).ShouldBeFalse();
    }

    [Fact]
    public void SpecificationEqualityComparer_Should_Deduplicate_Equal_Specifications()
    {
        HashSet<ISpecification<Customer>> set =
        [
            with(SpecificationEqualityComparer<Customer>.Instance),
            Spec.Where<Customer>(c => c.Age >= 18),
            Spec.Where<Customer>(x => x.Age >= 18),
            Spec.Where<Customer>(c => c.Location == "Amman"),
            Property<Customer>.For(c => c.Location).EqualTo("Amman")
        ];

        set.Count.ShouldBe(2);
    }
}
