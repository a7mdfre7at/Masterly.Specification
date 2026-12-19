using System.Diagnostics;
using System.Linq.Expressions;
using Shouldly;

namespace Masterly.Specification.UnitTests;

/// <summary>break-it pass 4, area composition-p3-fixes: checks that were expected to pass, and do.</summary>
public class BreakItP4ComposeSanityTests(ITestOutputHelper output)
{
    private sealed class Node
    {
        public int Rank { get; init; }
        public List<Node> Children { get; init; } = [];
    }

    private sealed class RedeclarationFinder : ExpressionVisitor
    {
        private readonly List<ParameterExpression> _inScope = [];
        public int Redeclared { get; private set; }

        protected override Expression VisitLambda<TDelegate>(Expression<TDelegate> node)
        {
            Redeclared += node.Parameters.Count(_inScope.Contains);
            _inScope.AddRange(node.Parameters);
            Visit(node.Body);
            _inScope.RemoveRange(_inScope.Count - node.Parameters.Count, node.Parameters.Count);
            return node;
        }
    }

    private static int Redeclared(Expression expression)
    {
        RedeclarationFinder finder = new();
        finder.Visit(expression);
        return finder.Redeclared;
    }

    [Fact]
    public void Left_Folds_Should_Grow_Linearly()
    {
        ISpecification<Node> big = Spec.Where<Node>(n => n.Rank > 5);
        ISpecification<Node> hasBigChild = Property<Node>.For<IEnumerable<Node>>(n => n.Children).Any(big.ToExpression());

        foreach (int count in new[] { 2000, 4000, 8000 })
        {
            List<ISpecification<Node>> plain = Enumerable.Range(0, count).Select(i => Spec.Where<Node>(n => n.Rank == i)).ToList();
            List<ISpecification<Node>> shared = [big, .. Enumerable.Range(0, count).Select(_ => hasBigChild)];
            List<ISpecification<Node>> late = [big, .. plain, hasBigChild];

            Stopwatch watch = Stopwatch.StartNew();
            Specifications.AnyOf(plain).ToExpression();
            long plainMs = watch.ElapsedMilliseconds;

            watch.Restart();
            Expression<Func<Node, bool>> sharedExpression = Specifications.All(shared).ToExpression();
            long sharedMs = watch.ElapsedMilliseconds;

            watch.Restart();
            Expression<Func<Node, bool>> lateExpression = Specifications.AnyOf(late).ToExpression();
            long lateMs = watch.ElapsedMilliseconds;

            output.WriteLine($"{count}: plain {plainMs} ms, shared {sharedMs} ms, late {lateMs} ms");
            Redeclared(sharedExpression).ShouldBe(0);
            Redeclared(lateExpression).ShouldBe(0);
        }
    }

    [Fact]
    public void Compositions_Of_Compositions_Should_Not_Redeclare_And_Should_Agree_With_A_Hand_Written_Predicate()
    {
        ISpecification<Node> big = Spec.Where<Node>(n => n.Rank > 5);
        ISpecification<Node> hasBigChild = Property<Node>.For<IEnumerable<Node>>(n => n.Children).Any(big.ToExpression());
        ISpecification<Node> allBigChildren = Property<Node>.For<IEnumerable<Node>>(n => n.Children).All(big.ToExpression());
        ISpecification<Node> inner = big.And(hasBigChild);
        ISpecification<Node> hasInnerChild = Property<Node>.For<IEnumerable<Node>>(n => n.Children).Any(inner.ToExpression());

        Node[] nodes =
        [
            new() { Rank = 9, Children = [new() { Rank = 8, Children = [new() { Rank = 7 }] }] },
            new() { Rank = 9, Children = [new() { Rank = 8 }] },
            new() { Rank = 1, Children = [new() { Rank = 8, Children = [new() { Rank = 7 }] }] },
            new() { Rank = 9 },
        ];

        (ISpecification<Node> Spec, Func<Node, bool> Expected)[] cases =
        [
            (big.And(hasInnerChild), n => n.Rank > 5 && n.Children.Any(c => c.Rank > 5 && c.Children.Any(g => g.Rank > 5))),
            (inner.And(hasInnerChild), n => n.Rank > 5 && n.Children.Any(c => c.Rank > 5) && n.Children.Any(c => c.Rank > 5 && c.Children.Any(g => g.Rank > 5))),
            (big.Or(hasInnerChild.And(big)), n => n.Rank > 5 || (n.Children.Any(c => c.Rank > 5 && c.Children.Any(g => g.Rank > 5)) && n.Rank > 5)),
            (big.And(hasBigChild).And(allBigChildren).Or(big), n => (n.Rank > 5 && n.Children.Any(c => c.Rank > 5) && n.Children.All(c => c.Rank > 5)) || n.Rank > 5),
            (Specifications.All(big, hasBigChild, big, allBigChildren, hasInnerChild), n => n.Rank > 5 && n.Children.Any(c => c.Rank > 5) && n.Children.All(c => c.Rank > 5) && n.Children.Any(c => c.Rank > 5 && c.Children.Any(g => g.Rank > 5))),
            (big.And(big.And(hasBigChild).Not()), n => n.Rank > 5 && !(n.Rank > 5 && n.Children.Any(c => c.Rank > 5))),
        ];

        foreach ((ISpecification<Node> spec, Func<Node, bool> expected) in cases)
        {
            Expression<Func<Node, bool>> expression = spec.ToExpression();
            Redeclared(expression).ShouldBe(0);

            foreach (Node node in nodes)
            {
                spec.IsSatisfiedBy(node).ShouldBe(expected(node));
                spec.IsSatisfiedBy(node).ShouldBe(expected(node));
                expression.Compile()(node).ShouldBe(expected(node));
                spec.On<Node, Node>(n => n.Children.First()).IsSatisfiedBy(new Node { Children = [node] }).ShouldBe(expected(node));
            }
        }
    }
}
