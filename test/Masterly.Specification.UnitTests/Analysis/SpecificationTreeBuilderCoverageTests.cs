using System.Linq.Expressions;
using Shouldly;

namespace Masterly.Specification.UnitTests;

public class SpecificationTreeBuilderCoverageTests
{
    private sealed class Customer
    {
        public int Age { get; init; }
        public bool IsPremium { get; init; }
        public string Location { get; init; } = "";
    }

    private sealed class AdultSpecification : Specification<Customer>
    {
        public override Expression<Func<Customer, bool>> ToExpression() => c => c.Age >= 18;
    }

    // A generic user class: its name is shown without the arity suffix.
    private sealed class MinimumAge<TMarker> : Specification<Customer>
    {
        public override Expression<Func<Customer, bool>> ToExpression() => c => c.Age >= 21;
    }

    private static readonly ISpecification<Customer> Adult = Spec.Where<Customer>(c => c.Age >= 18).Named("Adult");
    private static readonly ISpecification<Customer> Premium = Spec.Where<Customer>(c => c.IsPremium).Named("Premium");
    private static readonly ISpecification<Customer> Local = Spec.Where<Customer>(c => c.Location == "Amman").Named("Local");

    [Fact]
    public void Naming_A_Named_User_Class_Should_Keep_Both_Names_In_A_Group()
    {
        var spec = new AdultSpecification().Named("Grown up");

        var tree = spec.ToTree();

        tree.Kind.ShouldBe(SpecificationNodeKind.Group);
        tree.Description.ShouldBe("GROUP");
        tree.Label.ShouldBe("Grown up (GROUP)");
        tree.Children.Single().Label.ShouldBe("AdultSpecification: Age >= 18");
        spec.Describe().ShouldBe("AdultSpecification");
        spec.ToTreeString().ShouldBe(
            """
            Grown up (GROUP)
            `-- AdultSpecification: Age >= 18
            """.ReplaceLineEndings());
    }

    [Fact]
    public void A_Group_Should_Pass_Through_The_Outcome_Of_Its_Child()
    {
        var spec = new AdultSpecification().Named("Grown up");

        spec.Trace(new Customer { Age = 30 }).IsSatisfied.ShouldBeTrue();
        spec.Trace(new Customer { Age = 10 }).IsSatisfied.ShouldBeFalse();
        spec.Trace(new Customer { Age = 10 }).GetFailureReasons()
            .ShouldBe(["AdultSpecification: Age >= 18 was not satisfied (Age = 10)"]);
    }

    [Fact]
    public void A_Message_On_A_User_Class_Should_Keep_The_Class_Name()
    {
        var tree = new AdultSpecification().WithMessage("Too young").WithCode("AGE").ToTree();

        tree.Kind.ShouldBe(SpecificationNodeKind.Condition);
        tree.Name.ShouldBe("AdultSpecification");
        tree.Message.ShouldBe("Too young");
        tree.Code.ShouldBe("AGE");
    }

    [Fact]
    public void A_Named_Specification_Without_Any_Metadata_Should_Leave_The_Node_Unnamed()
    {
        var spec = new NamedSpecification<Customer>(Spec.Where<Customer>(c => c.Age >= 18), null);

        var tree = spec.ToTree();

        tree.Name.ShouldBeNull();
        tree.Message.ShouldBeNull();
        tree.Label.ShouldBe("Age >= 18");
    }

    [Fact]
    public void A_Generic_User_Class_Should_Be_Named_Without_Its_Arity()
    {
        new MinimumAge<string>().ToTree().Label.ShouldBe("MinimumAge: Age >= 21");
    }

    [Fact]
    public void Node_ToString_Should_Return_The_Label()
    {
        var tree = Adult.And(Premium).Named("Gold").ToTree();

        tree.ToString().ShouldBe("Gold (AND)");
        tree.Children[0].ToString().ShouldBe("Adult: Age >= 18");
    }

    [Fact]
    public void Describe_Should_Spell_Out_A_Conditional()
    {
        var spec = Spec.Where<Customer>(c => c.IsPremium ? c.Age >= 18 : c.Age >= 21 && c.Location == "Amman");

        spec.Describe().ShouldBe("""IF IsPremium THEN Age >= 18 ELSE (Age >= 21 AND Location == "Amman")""");
        spec.ToTree().Label.ShouldBe("IF / THEN / ELSE");
    }

    [Fact]
    public void Describe_Should_Not_Parenthesise_Cardinality_Operands()
    {
        Adult.And(Specifications.AtLeast(1, Premium, Local)).Describe()
            .ShouldBe("Adult AND AT LEAST 1 OF (Premium, Local)");
        Adult.Or(Specifications.AtMost(1, Premium, Local)).Describe()
            .ShouldBe("Adult OR AT MOST 1 OF (Premium, Local)");
    }

    [Fact]
    public void Constant_Conditions_Should_Take_Part_In_The_Logic_Analysis()
    {
        var always = Spec.Where<Customer>(c => true);
        var never = Spec.Where<Customer>(c => false);

        Adult.And(always).IsEquivalentTo(Adult).ShouldBeTrue();
        Adult.Or(never).IsEquivalentTo(Adult).ShouldBeTrue();
        Adult.And(never).IsMutuallyExclusiveWith(Adult).ShouldBeTrue();
        always.Analyze().IsTautology.ShouldBeTrue();
        never.Analyze().IsContradiction.ShouldBeTrue();
        Adult.Entails(always).ShouldBeTrue();
    }

    [Fact]
    public void Every_Binary_Operator_Should_Appear_In_The_Tree_And_Diagram()
    {
        Adult.Xor(Premium).Describe().ShouldBe("Adult XOR Premium");
        Adult.Iff(Premium).Describe().ShouldBe("Adult IFF Premium");
        Adult.Nand(Premium).Describe().ShouldBe("Adult NAND Premium");
        Adult.Nor(Premium).Describe().ShouldBe("Adult NOR Premium");
        Adult.AndNot(Premium).Describe().ShouldBe("Adult AND NOT Premium");
        Adult.Implies(Premium).Describe().ShouldBe("Adult IMPLIES Premium");
        Specifications.Exactly(1, Adult, Premium).ToMermaid().ShouldContain("EXACTLY 1");
    }
}
