using System.Linq.Expressions;
using Shouldly;

namespace Masterly.Specification.UnitTests;

/// <summary>
/// A subclass of a built-in specification can stand in for it everywhere (Liskov substitution). One that overrides
/// ToExpression() means what that says on every path; one that does not keeps its operands visible to the analysis.
/// </summary>
public class OperatorSubclassTests
{
    private sealed record Row(bool A, bool B, bool C);

    private static readonly Row[] Rows =
        [.. from a in (bool[])[false, true] from b in (bool[])[false, true] from c in (bool[])[false, true] select new Row(a, b, c)];

    private static readonly ISpecification<Row> A = Spec.Where<Row>(r => r.A);
    private static readonly ISpecification<Row> B = Spec.Where<Row>(r => r.B);

    // No operator over A and B can produce this, so a path that reads the operands instead of it is caught.
    private static readonly Expression<Func<Row, bool>> Own = r => r.C;

    private sealed class OwnAnd() : AndSpecification<Row>(A, B) { public override Expression<Func<Row, bool>> ToExpression() => Own; }
    private sealed class OwnOr() : OrSpecification<Row>(A, B) { public override Expression<Func<Row, bool>> ToExpression() => Own; }
    private sealed class OwnAndNot() : AndNotSpecification<Row>(A, B) { public override Expression<Func<Row, bool>> ToExpression() => Own; }
    private sealed class OwnXor() : XorSpecification<Row>(A, B) { public override Expression<Func<Row, bool>> ToExpression() => Own; }
    private sealed class OwnImplies() : ImpliesSpecification<Row>(A, B) { public override Expression<Func<Row, bool>> ToExpression() => Own; }
    private sealed class OwnIff() : IffSpecification<Row>(A, B) { public override Expression<Func<Row, bool>> ToExpression() => Own; }
    private sealed class OwnNand() : NandSpecification<Row>(A, B) { public override Expression<Func<Row, bool>> ToExpression() => Own; }
    private sealed class OwnNor() : NorSpecification<Row>(A, B) { public override Expression<Func<Row, bool>> ToExpression() => Own; }
    private sealed class OwnNot() : NotSpecification<Row>(A) { public override Expression<Func<Row, bool>> ToExpression() => Own; }
    private sealed class OwnAll() : AllSpecification<Row>(A, B) { public override Expression<Func<Row, bool>> ToExpression() => Own; }
    private sealed class OwnAnyOf() : AnyOfSpecification<Row>(A, B) { public override Expression<Func<Row, bool>> ToExpression() => Own; }
    private sealed class OwnExactly() : ExactlySpecification<Row>(1, A, B) { public override Expression<Func<Row, bool>> ToExpression() => Own; }
    private sealed class OwnAtLeast() : AtLeastSpecification<Row>(1, A, B) { public override Expression<Func<Row, bool>> ToExpression() => Own; }
    private sealed class OwnAtMost() : AtMostSpecification<Row>(1, A, B) { public override Expression<Func<Row, bool>> ToExpression() => Own; }
    private sealed class OwnNamed() : NamedSpecification<Row>(A, "Own", "Own message", "OWN") { public override Expression<Func<Row, bool>> ToExpression() => Own; }
    private sealed class OwnCached() : CachedSpecification<Row>(A) { public override Expression<Func<Row, bool>> ToExpression() => Own; }
    private sealed class OwnConditional() : ConditionalSpecification<Row>(r => r.A, B) { public override Expression<Func<Row, bool>> ToExpression() => Own; }

    // Implements the interface again instead of overriding: the interface is what every caller uses.
    private sealed class OwnThroughInterface() : AndSpecification<Row>(A, B), ISpecification<Row>
    {
        bool ISpecification<Row>.IsSatisfiedBy(Row row) => row.C;

        Expression<Func<Row, bool>> ISpecification<Row>.ToExpression() => Own;
    }

    // Implements only the expression again, and keeps the inherited evaluation.
    private sealed class OwnAndExpression() : AndSpecification<Row>(A, B), ISpecification<Row> { Expression<Func<Row, bool>> ISpecification<Row>.ToExpression() => Own; }
    private sealed class OwnExactlyExpression() : ExactlySpecification<Row>(1, A, B), ISpecification<Row> { Expression<Func<Row, bool>> ISpecification<Row>.ToExpression() => Own; }
    private sealed class OwnCachedExpression() : CachedSpecification<Row>(A), ISpecification<Row> { Expression<Func<Row, bool>> ISpecification<Row>.ToExpression() => Own; }
    private sealed class OwnNamedExpression() : NamedSpecification<Row>(A, nameof(OwnNamedExpression)), ISpecification<Row> { Expression<Func<Row, bool>> ISpecification<Row>.ToExpression() => Own; }

    private abstract class OwnBase() : AndSpecification<Row>(A, B) { public override Expression<Func<Row, bool>> ToExpression() => Own; }

    private sealed class OwnInherited : OwnBase;

    // Evaluation added on top of a class that overrides the expression alone: the base call still follows the expression.
    private abstract class OwnCountBase() : AtLeastSpecification<Row>(1, A, B) { public override Expression<Func<Row, bool>> ToExpression() => Own; }

    private sealed class OwnInheritedGuarded : OwnCountBase { public override bool IsSatisfiedBy(Row row) => row is not null && base.IsSatisfiedBy(row); }

    // Stands for EF.Functions.Like and the like: translated by a provider, not callable in memory.
    private static bool InDatabase(bool value) => throw new InvalidOperationException($"database only: {value}");

    private static readonly Expression<Func<Row, bool>> DatabaseOnly = r => InDatabase(r.A);

    // These write both members, and their in-memory form builds on the one of the library.
    private sealed class GuardedExactly() : ExactlySpecification<Row>(1, A, B)
    {
        public override bool IsSatisfiedBy(Row row) => row is not null && base.IsSatisfiedBy(row);
        public override Expression<Func<Row, bool>> ToExpression() => DatabaseOnly;
    }

    private sealed class GuardedAtLeast() : AtLeastSpecification<Row>(1, A, B)
    {
        public override bool IsSatisfiedBy(Row row) => row is not null && base.IsSatisfiedBy(row);
        public override Expression<Func<Row, bool>> ToExpression() => DatabaseOnly;
    }

    private sealed class GuardedAtMost() : AtMostSpecification<Row>(1, A, B)
    {
        public override bool IsSatisfiedBy(Row row) => row is not null && base.IsSatisfiedBy(row);
        public override Expression<Func<Row, bool>> ToExpression() => DatabaseOnly;
    }

    private sealed class GuardedConditional() : ConditionalSpecification<Row>(r => r.A, B)
    {
        public override bool IsSatisfiedBy(Row row) => row is not null && base.IsSatisfiedBy(row);
        public override Expression<Func<Row, bool>> ToExpression() => DatabaseOnly;
    }

    private sealed class GuardedNamed() : NamedSpecification<Row>(A, "Guarded")
    {
        public override bool IsSatisfiedBy(Row row) => row is not null && base.IsSatisfiedBy(row);
        public override Expression<Func<Row, bool>> ToExpression() => DatabaseOnly;
    }

    private sealed class GuardedCached() : CachedSpecification<Row>(A)
    {
        public override bool IsSatisfiedBy(Row row) => row is not null && base.IsSatisfiedBy(row);
        public override Expression<Func<Row, bool>> ToExpression() => DatabaseOnly;
    }

    private sealed class GuardedThroughInterface() : ExactlySpecification<Row>(1, A, B), ISpecification<Row>
    {
        bool ISpecification<Row>.IsSatisfiedBy(Row row) => row is not null && IsSatisfiedBy(row);
        Expression<Func<Row, bool>> ISpecification<Row>.ToExpression() => DatabaseOnly;
    }

    // A method that only shares the name with the evaluation is not one.
    private sealed class OwnWithOtherOverload() : ExactlySpecification<Row>(1, A, B)
    {
        public bool IsSatisfiedBy(Row row, bool strict) => strict && IsSatisfiedBy(row);
        public override Expression<Func<Row, bool>> ToExpression() => Own;
    }

    private sealed class PlainAnd() : AndSpecification<Row>(A, B);
    private sealed class PlainOr() : OrSpecification<Row>(A, B);
    private sealed class PlainAndNot() : AndNotSpecification<Row>(A, B);
    private sealed class PlainXor() : XorSpecification<Row>(A, B);
    private sealed class PlainImplies() : ImpliesSpecification<Row>(A, B);
    private sealed class PlainIff() : IffSpecification<Row>(A, B);
    private sealed class PlainNand() : NandSpecification<Row>(A, B);
    private sealed class PlainNor() : NorSpecification<Row>(A, B);
    private sealed class PlainNot() : NotSpecification<Row>(A);
    private sealed class PlainAll() : AllSpecification<Row>(A, B);
    private sealed class PlainAnyOf() : AnyOfSpecification<Row>(A, B);
    private sealed class PlainExactly() : ExactlySpecification<Row>(1, A, B);
    private sealed class PlainAtLeast() : AtLeastSpecification<Row>(1, A, B);
    private sealed class PlainAtMost() : AtMostSpecification<Row>(1, A, B);

    private static readonly ISpecification<Row>[] Overriding =
    [
        new OwnAnd(), new OwnOr(), new OwnAndNot(), new OwnXor(), new OwnImplies(), new OwnIff(), new OwnNand(), new OwnNor(),
        new OwnNot(), new OwnAll(), new OwnAnyOf(), new OwnExactly(), new OwnAtLeast(), new OwnAtMost(), new OwnNamed(),
        new OwnCached(), new OwnConditional(), new OwnThroughInterface(), new OwnInherited(),
        new OwnAndExpression(), new OwnExactlyExpression(), new OwnCachedExpression(), new OwnNamedExpression(), new OwnInheritedGuarded(),
        new OwnWithOtherOverload()
    ];

    private static readonly (ISpecification<Row> Subclass, ISpecification<Row> Plain, SpecificationNodeKind Kind)[] Inheriting =
    [
        (new PlainAnd(), A.And(B), SpecificationNodeKind.And), (new PlainOr(), A.Or(B), SpecificationNodeKind.Or),
        (new PlainAndNot(), A.AndNot(B), SpecificationNodeKind.AndNot), (new PlainXor(), A.Xor(B), SpecificationNodeKind.Xor),
        (new PlainImplies(), A.Implies(B), SpecificationNodeKind.Implies), (new PlainIff(), A.Iff(B), SpecificationNodeKind.Iff),
        (new PlainNand(), A.Nand(B), SpecificationNodeKind.Nand), (new PlainNor(), A.Nor(B), SpecificationNodeKind.Nor),
        (new PlainNot(), A.Not(), SpecificationNodeKind.Not), (new PlainAll(), Specifications.All(A, B), SpecificationNodeKind.And),
        (new PlainAnyOf(), Specifications.AnyOf(A, B), SpecificationNodeKind.Or),
        (new PlainExactly(), Specifications.Exactly(1, A, B), SpecificationNodeKind.Exactly),
        (new PlainAtLeast(), Specifications.AtLeast(1, A, B), SpecificationNodeKind.AtLeast),
        (new PlainAtMost(), Specifications.AtMost(1, A, B), SpecificationNodeKind.AtMost)
    ];

    public static TheoryData<string> OverridingNames => [.. Overriding.Select(s => s.GetType().Name)];

    public static TheoryData<string> InheritingNames => [.. Inheriting.Select(s => s.Subclass.GetType().Name)];

    private static ISpecification<Row> Override(string name) => Overriding.Single(s => s.GetType().Name == name);

    private static void ShouldMeanC(ISpecification<Row> specification)
    {
        foreach (Row row in Rows)
        {
            specification.IsSatisfiedBy(row).ShouldBe(row.C, $"IsSatisfiedBy {row}");
            specification.ToExpression().Compile()(row).ShouldBe(row.C, $"ToExpression {row}");
            specification.Trace(row).IsSatisfied.ShouldBe(row.C, $"Trace {row}");
        }

        specification.IsEquivalentTo(Spec.Where(Own)).ShouldBeTrue();
        specification.IsEquivalentTo(A.And(B)).ShouldBeFalse();
    }

    [Theory]
    [MemberData(nameof(OverridingNames))]
    public void An_Overridden_Expression_Should_Decide_On_Every_Path(string name)
    {
        ShouldMeanC(Override(name));
    }

    [Theory]
    [MemberData(nameof(OverridingNames))]
    public void An_Overridden_Expression_Should_Be_What_Is_Described(string name)
    {
        SpecificationNode node = Override(name).ToTree();

        node.Kind.ShouldBe(SpecificationNodeKind.Condition);
        node.Description.ShouldBe("C");
        node.Name.ShouldBe(name == nameof(OwnNamed) ? "Own" : name);
    }

    [Theory]
    [MemberData(nameof(OverridingNames))]
    public void An_Overridden_Expression_Should_Decide_Inside_Every_Combination(string name)
    {
        ISpecification<Row> own = Override(name);

        ShouldMeanC(own.And(own));
        ShouldMeanC(own.Or(own).Or(own));
        ShouldMeanC(own.Not().Not());
        ShouldMeanC(Spec.None<Row>().Xor(own));
        ShouldMeanC(Specifications.All(own, own));
        ShouldMeanC(Specifications.AtLeast(1, own, own));
        ShouldMeanC(own.Cached());
        ShouldMeanC(own.Memoized());
        ShouldMeanC(own.Instrumented());
    }

    [Theory]
    [MemberData(nameof(OverridingNames))]
    public void An_Overridden_Expression_Should_Survive_Naming(string name)
    {
        ISpecification<Row> own = Override(name);

        ShouldMeanC(own.Named("Renamed"));
        ShouldMeanC(own.WithMessage("Message"));
        ShouldMeanC(own.WithCode("CODE"));
        ShouldMeanC(own.Named("Renamed").WithMessage("Message").WithCode("CODE"));
    }

    [Theory]
    [MemberData(nameof(OverridingNames))]
    public void An_Overridden_Expression_Should_Decide_Counterfactuals_Policies_And_Scores(string name)
    {
        ISpecification<Row> own = Override(name);
        Policy<Row> policy = Policy.For<Row>().Require(own, "C is required");
        Scorecard<Row> scorecard = Scorecard.For<Row>().Add(own, 10);
        Row failing = new(true, true, false);
        Row passing = new(false, false, true);

        own.HowToSatisfy(failing).Best.ShouldNotBeNull().Changes.Single().Member.ShouldBe("C");
        own.HowToSatisfy(passing).IsAlreadyAchieved.ShouldBeTrue();
        policy.Evaluate(failing).IsSatisfied.ShouldBeFalse();
        policy.Evaluate(passing).IsSatisfied.ShouldBeTrue();
        scorecard.Score(failing).ShouldBe(0);
        scorecard.Score(passing).ShouldBe(10);
        scorecard.AtLeast(10).IsSatisfiedBy(failing).ShouldBeFalse();
        scorecard.AtLeast(10).Not().And(own).IsSatisfiedBy(passing).ShouldBeFalse();
    }

    [Theory]
    [MemberData(nameof(InheritingNames))]
    public void A_Subclass_Without_An_Override_Should_Keep_Its_Operands_And_Meaning(string name)
    {
        (ISpecification<Row> subclass, ISpecification<Row> plain, SpecificationNodeKind kind) =
            Inheriting.Single(i => i.Subclass.GetType().Name == name);

        SpecificationNode node = subclass.ToTree();

        node.Kind.ShouldBe(kind);
        node.Name.ShouldBe(name);
        node.Children.Select(c => c.Description).ShouldBe(kind == SpecificationNodeKind.Not ? ["A"] : ["A", "B"]);
        node.Count.ShouldBe(plain.ToTree().Count);
        node.Description.ShouldBe(plain.ToTree().Description);
        subclass.IsEquivalentTo(plain).ShouldBeTrue();

        foreach (Row row in Rows)
        {
            bool expected = plain.IsSatisfiedBy(row);
            subclass.IsSatisfiedBy(row).ShouldBe(expected);
            subclass.ToExpression().Compile()(row).ShouldBe(expected);
            subclass.Trace(row).IsSatisfied.ShouldBe(expected);
        }
    }

    [Fact]
    public void Metadata_Added_To_A_Named_Subclass_Should_Keep_Its_Name_Once()
    {
        SpecificationNode node = new OwnNamed().WithMessage("Other message").ToTree();

        node.Kind.ShouldBe(SpecificationNodeKind.Condition);
        node.Name.ShouldBe("Own");
        node.Message.ShouldBe("Other message");
        node.Code.ShouldBe("OWN");
    }

    [Fact]
    public void A_New_Name_For_A_Named_Subclass_With_Its_Own_Expression_Should_Keep_Both_Names()
    {
        SpecificationNode node = new OwnNamed().Named("Renamed").ToTree();

        node.Kind.ShouldBe(SpecificationNodeKind.Group);
        node.Name.ShouldBe("Renamed");
        node.Children.Single().Name.ShouldBe("Own");
    }

    [Fact]
    public void A_New_Name_For_A_Plain_Named_Specification_Should_Replace_The_Old_One()
    {
        NamedSpecification<Row> renamed = A.Named("Old").WithMessage("Message").WithCode("CODE").Named("New");

        renamed.Inner.ShouldBeSameAs(A);
        (renamed.Name, renamed.Message, renamed.Code).ShouldBe(("New", "Message", "CODE"));
    }

    private static readonly (ISpecification<Row> Guarded, ISpecification<Row> Plain)[] Guarding =
    [
        (new GuardedExactly(), Specifications.Exactly(1, A, B)), (new GuardedAtLeast(), Specifications.AtLeast(1, A, B)),
        (new GuardedAtMost(), Specifications.AtMost(1, A, B)),
        (new GuardedConditional(), new ConditionalSpecification<Row>(r => r.A, B)), (new GuardedNamed(), A), (new GuardedCached(), A),
        (new GuardedThroughInterface(), Specifications.Exactly(1, A, B))
    ];

    public static TheoryData<string> GuardingNames => [.. Guarding.Select(s => s.Guarded.GetType().Name)];

    [Theory]
    [MemberData(nameof(GuardingNames))]
    public void A_Subclass_That_Writes_Both_Members_Should_Reach_The_Library_Evaluation_Through_Its_Base(string name)
    {
        (ISpecification<Row> guarded, ISpecification<Row> plain) = Guarding.Single(g => g.Guarded.GetType().Name == name);

        guarded.IsSatisfiedBy(null!).ShouldBeFalse();
        foreach (Row row in Rows)
            guarded.IsSatisfiedBy(row).ShouldBe(plain.IsSatisfiedBy(row), $"{row}");

        Should.Throw<InvalidOperationException>(() => guarded.ToExpression().Compile()(Rows[0])).Message.ShouldStartWith("database only");
    }

    [Fact]
    public void The_Compiled_Predicate_Of_A_Cached_Subclass_Should_Agree_With_Its_Evaluation()
    {
        foreach (Row row in Rows)
        {
            new OwnCached().CompiledPredicate(row).ShouldBe(row.C);
            new OwnCachedExpression().CompiledPredicate(row).ShouldBe(row.C);
            new GuardedCached().CompiledPredicate(row).ShouldBe(row.A);
        }
    }

    [Fact]
    public void The_Conversion_To_An_Expression_Should_Follow_An_Implementation_Of_The_Interface()
    {
        Expression<Func<Row, bool>> converted = new OwnAndExpression();

        converted.ShouldBeSameAs(Own);
    }

    [Theory]
    [InlineData(nameof(PlainExactly))]
    [InlineData(nameof(PlainAtLeast))]
    [InlineData(nameof(PlainAtMost))]
    [InlineData(nameof(PlainNamed))]
    [InlineData(nameof(PlainConditional))]
    public void Evaluating_A_Subclass_Without_An_Override_Should_Not_Allocate(string name)
    {
        ISpecification<Row> a = A.Cached();
        ISpecification<Row> b = B.Cached();
        ISpecification<Row> specification = name switch
        {
            nameof(PlainExactly) => new CachedExactly(a, b),
            nameof(PlainAtLeast) => new CachedAtLeast(a, b),
            nameof(PlainAtMost) => new CachedAtMost(a, b),
            nameof(PlainNamed) => new PlainNamed(a),
            _ => new PlainConditional(a)
        };
        Row row = Rows[^1];
        for (int i = 0; i < 100; i++)
            specification.IsSatisfiedBy(row);

        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 1000; i++)
            specification.IsSatisfiedBy(row);

        // One delegate per evaluation would be 64,000 bytes or more.
        (GC.GetAllocatedBytesForCurrentThread() - before).ShouldBeLessThan(10_000);
    }

    private sealed class CachedExactly(params ISpecification<Row>[] operands) : ExactlySpecification<Row>(1, operands);
    private sealed class CachedAtLeast(params ISpecification<Row>[] operands) : AtLeastSpecification<Row>(1, operands);
    private sealed class CachedAtMost(params ISpecification<Row>[] operands) : AtMostSpecification<Row>(1, operands);
    private sealed class PlainNamed(ISpecification<Row> inner) : NamedSpecification<Row>(inner, "Plain");
    private sealed class PlainConditional(ISpecification<Row> whenTrue) : ConditionalSpecification<Row>(r => r.A, whenTrue);

    [Fact]
    public void The_Same_Name_Given_Again_Around_A_Wrapper_Should_Keep_The_Inner_Message_And_Code()
    {
        ISpecification<Row> inner = A.Named("Adult").WithMessage("Inner message").WithCode("IN");

        SpecificationNode node = inner.Cached().Named("Adult").WithMessage("Outer message").ToTree();

        (node.Kind, node.Name, node.Message, node.Code).ShouldBe((SpecificationNodeKind.Group, "Adult", "Outer message", null));
        SpecificationNode child = node.Children.Single();
        (child.Name, child.Message, child.Code).ShouldBe(("Adult", "Inner message", "IN"));
    }

    [Fact]
    public void A_Class_Named_After_Itself_Should_Stay_A_Group_Around_The_Class()
    {
        SpecificationNode node = new PlainAnd().Named(nameof(PlainAnd)).ToTree();

        node.Kind.ShouldBe(SpecificationNodeKind.Group);
        node.Name.ShouldBe(nameof(PlainAnd));
        node.Children.Single().Name.ShouldBe(nameof(PlainAnd));
    }
}
