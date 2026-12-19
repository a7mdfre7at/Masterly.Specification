using System.Linq.Expressions;
using Shouldly;

namespace Masterly.Specification.UnitTests;

/// <summary>
/// break-it follow-ups round 2, composition lane (follow-up of FC9): a threshold's expression walks each criterion
/// (rebinding its parameter, looking for a criterion out of reach and for code that can ask the threshold) with no stack
/// guard, so a criterion thousands of levels deep overflowed the stack.
/// </summary>
public class BreakItFollowup2CompositionScorecardStackTests
{
    private sealed class Row
    {
        public int Id { get; set; }
    }

    private const int Depth = 20_000;

    // r => r.Id == 0 || r.Id == 1 || ... (or &&), built by hand, left-deep.
    private static ISpecification<Row> Deep(bool and)
    {
        ParameterExpression row = Expression.Parameter(typeof(Row), "r");
        Expression id = Expression.Property(row, nameof(Row.Id));
        Expression body = Expression.GreaterThanOrEqual(id, Expression.Constant(0));
        for (int i = 1; i < Depth; i++)
        {
            Expression next = Expression.NotEqual(id, Expression.Constant(-i));
            body = and ? Expression.AndAlso(body, next) : Expression.OrElse(body, next);
        }

        return Spec.Where(Expression.Lambda<Func<Row, bool>>(body, row));
    }

    private static void OnAThreadOf(int stackSize, Action call)
    {
        Exception? failure = null;
        Thread thread = new(() =>
        {
            try
            {
                call();
            }
            catch (Exception exception)
            {
                failure = exception;
            }
        }, stackSize);
        thread.Start();
        thread.Join();
        failure.ShouldBeNull();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Threshold_Expression_With_A_Criterion_20000_Levels_Deep_On_A_512KB_Thread_Should_Not_Overflow_The_Stack(bool and)
    {
        Scorecard<Row> scorecard = Scorecard.For<Row>().Add(Deep(and), 10, "Deep").Add(r => r.Id > 5, 5, "High");
        ISpecification<Row> threshold = scorecard.AtLeast(10);

        OnAThreadOf(512 * 1024, () =>
        {
            threshold.ToExpression().Body.NodeType.ShouldBe(ExpressionType.GreaterThanOrEqual);
            scorecard.ToExpression().Body.NodeType.ShouldBe(ExpressionType.Add);
        });
    }
}
