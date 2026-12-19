using System.Linq.Expressions;
using Shouldly;

namespace Masterly.Specification.UnitTests;

/// <summary>
/// break-it pass 2: combining a specification with the same specification quantified over a collection
/// of the same type yields a lambda whose nested lambda declares the outer parameter again.
/// </summary>
public class BreakItP2ShadowedParameterTests
{
    private sealed class Node
    {
        public int Value { get; set; }
        public Node? Parent { get; set; }
        public List<Node> Children { get; set; } = [];
    }

    private static readonly ISpecification<Node> Big = Spec.Where<Node>(n => n.Value > 5);

    private static ParameterExpression[] NestedLambdaParameters(LambdaExpression lambda)
    {
        Collector collector = new();
        collector.Visit(lambda.Body);
        return [.. collector.Parameters];
    }

    private sealed class Collector : ExpressionVisitor
    {
        public List<ParameterExpression> Parameters { get; } = [];

        protected override Expression VisitLambda<TDelegate>(Expression<TDelegate> node)
        {
            Parameters.AddRange(node.Parameters);
            return base.VisitLambda(node);
        }
    }

    [Fact]
    public void And_Should_Not_Reuse_The_Outer_Parameter_As_The_Parameter_Of_A_Nested_Lambda()
    {
        ISpecification<Node> bigWithBigChild = Big.And(Big.ForAny<Node, Node>(n => n.Children));

        Expression<Func<Node, bool>> expression = bigWithBigChild.ToExpression();

        NestedLambdaParameters(expression).ShouldNotContain(expression.Parameters[0]);
    }

    [Fact]
    public void ForAny_Applied_Twice_With_One_Selector_Should_Not_Reuse_The_Outer_Parameter()
    {
        Expression<Func<Node, IEnumerable<Node>>> children = n => n.Children;
        ISpecification<Node> hasBigGrandchild = Big.ForAny(children).ForAny(children);

        Expression<Func<Node, bool>> expression = hasBigGrandchild.ToExpression();

        NestedLambdaParameters(expression).ShouldNotContain(expression.Parameters[0]);
    }

    [Fact]
    public void A_Composed_Specification_Should_Still_Map_Onto_A_Parent_Whichever_Side_Was_Written_First()
    {
        Node parent = new() { Value = 10, Children = [new Node { Value = 7 }] };
        Node holder = new() { Parent = parent };

        // "has a big child AND is big" maps fine ...
        ISpecification<Node> childFirst = Big.ForAny<Node, Node>(n => n.Children).And(Big);
        childFirst.On<Node, Node>(n => n.Parent!).IsSatisfiedBy(holder).ShouldBeTrue();

        // ... "is big AND has a big child" is the same rule with the operands swapped.
        ISpecification<Node> selfFirst = Big.And(Big.ForAny<Node, Node>(n => n.Children));
        selfFirst.IsSatisfiedBy(parent).ShouldBeTrue();
        selfFirst.On<Node, Node>(n => n.Parent!).IsSatisfiedBy(holder).ShouldBeTrue();
    }

    [Fact]
    public void Narrow_Should_Accept_A_Composed_Specification()
    {
        ISpecification<Node> selfFirst = Big.And(Big.ForAny<Node, Node>(n => n.Children));
        Node parent = new() { Value = 10, Children = [new Node { Value = 7 }] };

        selfFirst.Narrow<Node, Node>().IsSatisfiedBy(parent).ShouldBeTrue();
    }

    [Fact]
    public void Widen_Should_Accept_A_Composed_Specification()
    {
        ISpecification<Node> selfFirst = Big.And(Big.ForAny<Node, Node>(n => n.Children));
        Node parent = new() { Value = 10, Children = [new Node { Value = 7 }] };

        selfFirst.Widen<Node, Node>().IsSatisfiedBy(parent).ShouldBeTrue();
    }

    [Fact]
    public void HowToSatisfy_Should_Only_Suggest_Changes_That_Work_On_A_Composed_Specification()
    {
        ISpecification<Node> selfFirst = Big.And(Big.ForAny<Node, Node>(n => n.Children));
        Node node = new() { Value = 10, Children = [new Node { Value = 1 }] };
        selfFirst.IsSatisfiedBy(node).ShouldBeFalse();

        CounterfactualResult result = selfFirst.HowToSatisfy(node);

        foreach (Counterfactual alternative in result.Alternatives)
        {
            // Apply the suggestion to a copy of the node and check it against the specification.
            Node changed = new() { Value = node.Value, Children = node.Children };
            foreach (MemberChange change in alternative.Changes)
            {
                change.Member.ShouldBe(nameof(Node.Value));
                changed.Value = (int)change.To!;
            }

            selfFirst.IsSatisfiedBy(changed).ShouldBeTrue($"suggested '{alternative}' does not make the node pass");
        }
    }
}
