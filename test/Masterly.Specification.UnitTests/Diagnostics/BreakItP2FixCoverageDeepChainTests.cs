using System.Linq.Expressions;
using Shouldly;

namespace Masterly.Specification.UnitTests;

/// <summary>
/// Explain and Evaluate walk the expression recursively; a chain this long only survives because the
/// walk moves to a fresh stack when the current one runs low.
/// </summary>
public class BreakItP2FixCoverageDeepChainTests
{
    private const int Depth = 5000;

    private sealed class Row
    {
        public int Id { get; set; }
    }

    private sealed class ChainSpecification : Specification<Row>
    {
        public override Expression<Func<Row, bool>> ToExpression()
        {
            ParameterExpression row = Expression.Parameter(typeof(Row), "r");
            Expression id = Expression.Property(row, nameof(Row.Id));
            Expression body = Expression.Equal(id, Expression.Constant(0));
            for (int i = 1; i < Depth; i++)
                body = Expression.OrElse(body, Expression.Equal(id, Expression.Constant(i)));

            return Expression.Lambda<Func<Row, bool>>(body, row);
        }
    }

    [Fact]
    public void Explain_Should_Survive_A_Long_Chain()
    {
        new ChainSpecification().Explain().ShouldEndWith("(Id == 4999)");
    }

    [Fact]
    public void Evaluate_Should_Survive_A_Long_Chain()
    {
        EvaluationResult result = new ChainSpecification().Evaluate(new Row { Id = Depth - 1 });

        result.IsSatisfied.ShouldBeTrue();
        result.Details.Count.ShouldBe(Depth);
    }
}
