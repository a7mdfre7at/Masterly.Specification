using System.Linq.Expressions;
using System.Reflection;
using Shouldly;

namespace Masterly.Specification.UnitTests;

/// <summary>
/// Every operator describes itself to the features that read it, so each is checked here against one truth table on
/// every path, and a new operator that forgets to describe itself fails a test rather than losing its structure.
/// </summary>
public class OperatorContractTests
{
    private sealed record Row(bool A, bool B);

    private static readonly Row[] Rows = [new(false, false), new(false, true), new(true, false), new(true, true)];

    private static readonly ISpecification<Row> A = Spec.Where<Row>(r => r.A).Named("A");
    private static readonly ISpecification<Row> B = Spec.Where<Row>(r => r.B).Named("B");

    // The outcomes are for Rows, in order.
    public static TheoryData<string, SpecificationNodeKind, bool[], string> Operators => new()
    {
        { "And", SpecificationNodeKind.And, [false, false, false, true], "AND" },
        { "Or", SpecificationNodeKind.Or, [false, true, true, true], "OR" },
        { "AndNot", SpecificationNodeKind.AndNot, [false, false, true, false], "AND NOT" },
        { "Xor", SpecificationNodeKind.Xor, [false, true, true, false], "XOR" },
        { "Implies", SpecificationNodeKind.Implies, [true, true, false, true], "IMPLIES" },
        { "Iff", SpecificationNodeKind.Iff, [true, false, false, true], "IFF" },
        { "Nand", SpecificationNodeKind.Nand, [true, true, true, false], "NAND" },
        { "Nor", SpecificationNodeKind.Nor, [true, false, false, false], "NOR" },
        { "All", SpecificationNodeKind.And, [false, false, false, true], "AND" },
        { "AnyOf", SpecificationNodeKind.Or, [false, true, true, true], "OR" },
        { "Exactly", SpecificationNodeKind.Exactly, [false, true, true, false], "EXACTLY 1" },
        { "AtLeast", SpecificationNodeKind.AtLeast, [false, true, true, true], "AT LEAST 1" },
        { "AtMost", SpecificationNodeKind.AtMost, [true, true, true, false], "AT MOST 1" }
    };

    public static TheoryData<string> Names =>
        ["And", "Or", "AndNot", "Xor", "Implies", "Iff", "Nand", "Nor", "All", "AnyOf", "Exactly", "AtLeast", "AtMost"];

    private static ISpecification<Row> Create(string name, ISpecification<Row> a, ISpecification<Row> b) => name switch
    {
        "And" => a.And(b),
        "Or" => a.Or(b),
        "AndNot" => a.AndNot(b),
        "Xor" => a.Xor(b),
        "Implies" => a.Implies(b),
        "Iff" => a.Iff(b),
        "Nand" => a.Nand(b),
        "Nor" => a.Nor(b),
        "All" => Specifications.All(a, b),
        "AnyOf" => Specifications.AnyOf(a, b),
        "Exactly" => Specifications.Exactly(1, a, b),
        "AtLeast" => Specifications.AtLeast(1, a, b),
        _ => Specifications.AtMost(1, a, b)
    };

    [Theory]
    [MemberData(nameof(Operators))]
    public void An_Operator_Should_Have_One_Truth_Table_On_Every_Path(string name, SpecificationNodeKind kind, bool[] outcomes, string description)
    {
        ISpecification<Row> specification = Create(name, A, B);
        SpecificationNode node = specification.ToTree();

        node.Kind.ShouldBe(kind);
        node.Description.ShouldBe(description);
        node.Children.Select(c => c.Name).ShouldBe(["A", "B"]);
        Rows.Select(specification.IsSatisfiedBy).ShouldBe(outcomes);
        Rows.Select(specification.ToExpression().Compile()).ShouldBe(outcomes);
        Rows.Select(r => specification.Trace(r).IsSatisfied).ShouldBe(outcomes);
        Rows.Select(specification.Simplify().IsSatisfiedBy).ShouldBe(outcomes);
    }

    [Theory]
    [MemberData(nameof(Names))]
    public void An_Expression_Should_Share_One_Parameter_And_Invoke_Nothing(string name)
    {
        // Operands with parameters of their own, nested in another operator on both sides.
        Expression<Func<Row, bool>> expression = Create(name, Create(name, A, B), Create(name, B, A)).ToExpression();
        ParameterCollector collector = new();

        collector.Visit(expression.Body);

        collector.Parameters.ShouldBe([expression.Parameters.Single()]);
        collector.Invocations.ShouldBe(0);
    }

    [Fact]
    public void Every_Combining_Specification_Of_The_Library_Should_Describe_Its_Operands()
    {
        // Found by reflection, so an operator added later is covered without touching this test. A conditional reads
        // its condition as a delegate, which has no structure to describe.
        Type[] combining = [.. typeof(ISpecification<>).Assembly.GetExportedTypes()
            .Where(t => t is { IsClass: true, IsAbstract: false } && t.GetGenericArguments().Length == 1 && t != typeof(ConditionalSpecification<>))
            .Where(t => IsSpecification(t) && t.GetConstructors().Any(c => c.GetParameters().Any(TakesOperands)))];

        combining.Length.ShouldBeGreaterThanOrEqualTo(14);

        foreach (Type definition in combining)
        {
            SpecificationNode tree = Construct(definition.MakeGenericType(typeof(Row))).ToTree();

            tree.DescendantsAndSelf().Any(n => n.Name == "A").ShouldBeTrue($"{definition.Name} does not describe its operands");
        }

        static bool IsSpecification(Type type) =>
            type.GetInterfaces().Any(i => i.IsGenericType && i.GetGenericTypeDefinition() == typeof(ISpecification<>));

        static bool TakesOperands(ParameterInfo parameter) =>
            (parameter.ParameterType.IsArray ? parameter.ParameterType.GetElementType()! : parameter.ParameterType).Name == typeof(ISpecification<>).Name;

        static ISpecification<Row> Construct(Type type)
        {
            ConstructorInfo constructor = type.GetConstructors().First(c => c.GetParameters().Any(TakesOperands));
            int operands = 0;
            object?[] arguments = [.. constructor.GetParameters().Select(object? (p) =>
                p.ParameterType == typeof(int) ? 1
                : p.ParameterType == typeof(ISpecification<Row>[]) ? (ISpecification<Row>[])[A, B]
                : p.ParameterType == typeof(ISpecification<Row>) ? operands++ == 0 ? A : B
                : null)];
            return (ISpecification<Row>)constructor.Invoke(arguments);
        }
    }

    [Theory]
    [InlineData("AndNot", "BA")]
    [InlineData("And", "AB")]
    [InlineData("Or", "AB")]
    [InlineData("Xor", "AB")]
    [InlineData("Implies", "AB")]
    [InlineData("Iff", "AB")]
    [InlineData("Nand", "AB")]
    [InlineData("Nor", "AB")]
    public void Operands_Should_Be_Built_In_The_Order_Of_Version_2(string name, string order)
    {
        List<string> built = [];

        Create(name, new Recorded("A", r => r.A, built), new Recorded("B", r => r.B, built)).ToExpression();

        string.Concat(built).ShouldBe(order);
    }

    [Theory]
    [InlineData("And", "Or", SpecificationNodeKind.And)]
    [InlineData("Or", "And", SpecificationNodeKind.Or)]
    public void A_Chain_Should_Read_As_One_Operator_And_Keep_Other_Operators_Apart(string name, string other, SpecificationNodeKind kind)
    {
        ISpecification<Row> chain = Create(name, Create(name, Create(name, A, B), A), B);
        ISpecification<Row> mixed = Create(name, Create(other, A, B), B);

        chain.ToTree().Kind.ShouldBe(kind);
        chain.ToTree().Children.Select(c => c.Name).ShouldBe(["A", "B", "A", "B"]);
        mixed.ToTree().Children.Count.ShouldBe(2);
        mixed.ToTree().Children[0].Children.Select(c => c.Name).ShouldBe(["A", "B"]);
    }

    [Fact]
    public void A_User_Defined_Composite_Should_Be_Read_From_Its_Expression()
    {
        // CompositeSpecification<T> is public, so a user can write an operator the library does not know.
        ISpecification<Row> specification = new Converse(A, B);

        specification.ToTree().Name.ShouldBe(nameof(Converse));
        specification.Or(A).ToTree().Children.Count.ShouldBe(2);

        foreach (Row row in Rows)
        {
            bool expected = row.A || !row.B;
            specification.IsSatisfiedBy(row).ShouldBe(expected);
            specification.Trace(row).IsSatisfied.ShouldBe(expected);
            specification.And(specification).IsSatisfiedBy(row).ShouldBe(expected);
        }
    }

    [Theory]
    [InlineData(999)]
    [InlineData(1000)]
    [InlineData(1001)]
    [InlineData(2500)]
    public void A_Run_Around_The_Balanced_Limit_Should_Keep_Its_Meaning(int length)
    {
        // Past 1000 operands a run is joined as a balanced tree.
        ISpecification<Row> every = Enumerable.Repeat(A, length - 1).Append(B).Aggregate((l, r) => l.And(r));
        ISpecification<Row> any = Enumerable.Repeat(A, length - 1).Append(B).Aggregate((l, r) => l.Or(r));

        Rows.Select(every.IsSatisfiedBy).ShouldBe([false, false, false, true]);
        Rows.Select(any.IsSatisfiedBy).ShouldBe([false, true, true, true]);
        every.ToTree().Children.Count.ShouldBe(length);
    }

    private sealed class Converse(ISpecification<Row> left, ISpecification<Row> right) : CompositeSpecification<Row>(left, right)
    {
        public override Expression<Func<Row, bool>> ToExpression() => Left.Or(Right.Not()).ToExpression();
    }

    private sealed class Recorded(string name, Expression<Func<Row, bool>> expression, List<string> built) : Specification<Row>
    {
        public override Expression<Func<Row, bool>> ToExpression()
        {
            built.Add(name);
            return expression;
        }
    }

    private sealed class ParameterCollector : ExpressionVisitor
    {
        public HashSet<ParameterExpression> Parameters { get; } = [];

        public int Invocations { get; private set; }

        protected override Expression VisitParameter(ParameterExpression node)
        {
            Parameters.Add(node);
            return node;
        }

        protected override Expression VisitInvocation(InvocationExpression node)
        {
            Invocations++;
            return base.VisitInvocation(node);
        }
    }

    [Fact]
    public void Composites_Should_Expose_Their_Specifications_In_The_Given_Order()
    {
        ISpecification<string> first = Spec.Where<string>(s => s.Length > 1);
        ISpecification<string> second = Spec.Where<string>(s => s.Length > 2);

        new AllSpecification<string>(first, second).Specifications.ShouldBe([first, second]);
        new AnyOfSpecification<string>(first, second).Specifications.ShouldBe([first, second]);
        new ExactlySpecification<string>(1, first, second).Specifications.ShouldBe([first, second]);
        new AtLeastSpecification<string>(1, first, second).Specifications.ShouldBe([first, second]);
        new AtMostSpecification<string>(1, first, second).Specifications.ShouldBe([first, second]);
    }
}
