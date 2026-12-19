using System.Linq.Expressions;
using Shouldly;

namespace Masterly.Specification.UnitTests;

/// <summary>break-it pass 4, area composition-p3-fixes: what the lambda-declaration detector in Compose does.</summary>
public class BreakItP4ComposeDetectorTests
{
    private sealed class Node
    {
        public int Rank { get; init; }
        public string? Name { get; init; }
        public List<Node> Children { get; init; } = [];
    }

    // The classic way to write a recursive lambda: a local that the lambda captures.
    // "This node and every node beneath it ranks above 5."
    [Fact]
    public void A_Recursive_Predicate_Should_Compose_As_The_Second_Operand()
    {
        Expression<Func<Node, bool>> wholeTreeHigh = null!;
        wholeTreeHigh = n => n.Rank > 5 && n.Children.AsQueryable().All(wholeTreeHigh);

        Node tree = new() { Rank = 9, Name = "root", Children = [new Node { Rank = 7, Children = [new Node { Rank = 6 }] }] };
        Node bad = new() { Rank = 9, Name = "root", Children = [new Node { Rank = 7, Children = [new Node { Rank = 2 }] }] };

        // Control: on its own, and as the first operand, it works.
        Spec.Where(wholeTreeHigh).IsSatisfiedBy(tree).ShouldBeTrue();
        Spec.Where(wholeTreeHigh).IsSatisfiedBy(bad).ShouldBeFalse();
        Spec.Where(wholeTreeHigh).And(Spec.Where<Node>(n => n.Name != null)).IsSatisfiedBy(tree).ShouldBeTrue();

        ISpecification<Node> named = Spec.Where<Node>(n => n.Name != null);
        ISpecification<Node> both = named.And(Spec.Where(wholeTreeHigh));

        both.IsSatisfiedBy(tree).ShouldBeTrue();
        both.IsSatisfiedBy(bad).ShouldBeFalse();
    }
}
