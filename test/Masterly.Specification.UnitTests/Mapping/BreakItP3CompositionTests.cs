using System.Linq.Expressions;
using Shouldly;

namespace Masterly.Specification.UnitTests;

/// <summary>
/// break-it pass 3, area composition-p2-fixes. Each test states the behaviour the pass 2 fixes claim.
/// </summary>
public class BreakItP3CompositionTests
{
    private sealed class Node
    {
        public int Value { get; set; }
        public string? Name { get; set; }
        public DateTime Expires { get; set; }
        public Node? Parent { get; set; }
        public List<Node> Children { get; set; } = [];
    }

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private static readonly ISpecification<Node> Big = Spec.Where<Node>(n => n.Value > 5);

    /// <summary>Finds a parameter that a lambda declares while an enclosing lambda already declares it.</summary>
    private sealed class RedeclarationFinder : ExpressionVisitor
    {
        private readonly List<ParameterExpression> _inScope = [];

        public List<ParameterExpression> Redeclared { get; } = [];

        protected override Expression VisitLambda<TDelegate>(Expression<TDelegate> node)
        {
            foreach (ParameterExpression parameter in node.Parameters)
            {
                if (_inScope.Contains(parameter))
                    Redeclared.Add(parameter);
            }

            _inScope.AddRange(node.Parameters);
            Visit(node.Body);
            _inScope.RemoveRange(_inScope.Count - node.Parameters.Count, node.Parameters.Count);
            return node;
        }
    }

    private static List<ParameterExpression> Redeclared(LambdaExpression lambda)
    {
        RedeclarationFinder finder = new();
        finder.Visit(lambda);
        return finder.Redeclared;
    }

    // ---- Finding 1: Property.For(collection).Any / All still embed the caller's lambda as it is ----

    [Fact]
    public void Property_Any_Should_Not_Redeclare_The_Outer_Parameter_When_Combined_With_The_Same_Specification()
    {
        ISpecification<Node> hasBigChild = Property<Node>.For<IEnumerable<Node>>(n => n.Children).Any(Big.ToExpression());
        ISpecification<Node> bigWithBigChild = Big.And(hasBigChild);

        Redeclared(bigWithBigChild.ToExpression()).ShouldBeEmpty();
    }

    [Fact]
    public void Property_All_Should_Not_Redeclare_The_Outer_Parameter_When_Combined_With_The_Same_Specification()
    {
        ISpecification<Node> allChildrenBig = Property<Node>.For<IEnumerable<Node>>(n => n.Children).All(Big.ToExpression());
        ISpecification<Node> bigWithBigChildren = Big.And(allChildrenBig);

        Redeclared(bigWithBigChildren.ToExpression()).ShouldBeEmpty();
    }

    [Fact]
    public void A_Specification_Composed_With_Property_Any_Should_Still_Map_Onto_A_Parent()
    {
        Node parent = new() { Value = 10, Children = [new Node { Value = 7 }] };
        Node holder = new() { Parent = parent };

        ISpecification<Node> hasBigChild = Property<Node>.For<IEnumerable<Node>>(n => n.Children).Any(Big.ToExpression());

        // Control: the operands in the other order map.
        hasBigChild.And(Big).On<Node, Node>(n => n.Parent!).IsSatisfiedBy(holder).ShouldBeTrue();

        ISpecification<Node> selfFirst = Big.And(hasBigChild);
        selfFirst.IsSatisfiedBy(parent).ShouldBeTrue();
        selfFirst.On<Node, Node>(n => n.Parent!).IsSatisfiedBy(holder).ShouldBeTrue();
    }

    [Fact]
    public void A_Specification_Composed_With_Property_Any_Should_Still_Narrow_And_Widen()
    {
        Node parent = new() { Value = 10, Children = [new Node { Value = 7 }] };
        ISpecification<Node> hasBigChild = Property<Node>.For<IEnumerable<Node>>(n => n.Children).Any(Big.ToExpression());
        ISpecification<Node> selfFirst = Big.And(hasBigChild);

        selfFirst.Narrow<Node, Node>().IsSatisfiedBy(parent).ShouldBeTrue();
        selfFirst.Widen<Node, Node>().IsSatisfiedBy(parent).ShouldBeTrue();
    }

    // ---- Finding 2: On applied twice with one selector nests the selector's lambda inside itself ----

    // ---- Finding 3: a null bound ----

    // ---- Finding 5: other combinators that still freeze the inner expression ----
}
