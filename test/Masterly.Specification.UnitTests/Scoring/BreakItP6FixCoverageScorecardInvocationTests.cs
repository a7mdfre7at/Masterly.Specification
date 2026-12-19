using System.Linq.Expressions;
using Shouldly;

namespace Masterly.Specification.UnitTests;

public class BreakItP6FixCoverageScorecardInvocationTests
{
    private sealed class Item
    {
        public bool A { get; set; }
    }

    private sealed class CallFinder : ExpressionVisitor
    {
        public bool Found { get; private set; }

        protected override Expression VisitMethodCall(MethodCallExpression node)
        {
            Found = true;
            return base.VisitMethodCall(node);
        }
    }

    [Fact]
    public void Threshold_Should_Not_Guard_A_Criterion_That_Invokes_An_Inline_Lambda()
    {
        Expression<Func<Item, bool>> isA = x => x.A;
        ParameterExpression parameter = Expression.Parameter(typeof(Item), "x");
        Scorecard<Item> card = Scorecard.For<Item>()
            .Add(Expression.Lambda<Func<Item, bool>>(Expression.Invoke(isA, parameter), parameter), 5, "A");
        ISpecification<Item> threshold = card.AtLeast(5);

        CallFinder finder = new();
        finder.Visit(threshold.ToExpression());

        finder.Found.ShouldBeFalse();
        new[] { new Item { A = true }, new Item() }.AsQueryable().Count(threshold.ToExpression()).ShouldBe(1);
    }
}
