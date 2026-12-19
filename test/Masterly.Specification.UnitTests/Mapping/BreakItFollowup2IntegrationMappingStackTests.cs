using System.Linq.Expressions;
using Shouldly;

namespace Masterly.Specification.UnitTests;

/// <summary>
/// break-it follow-ups round 2, integration: On / Narrow / Widen substitute the parameter with
/// ExpressionParameterReplacer, which recursed with no stack guard, so a specification thousands of levels deep
/// overflowed the stack when it was mapped.
/// </summary>
public class BreakItFollowup2IntegrationMappingStackTests
{
    private class Row
    {
        public int Id { get; set; }
    }

    private sealed class DerivedRow : Row;

    private sealed class Parent
    {
        public Row Row { get; set; } = new();
    }

    private const int Depth = 20_000;

    // r => r.Id == 0 + 0 + ... + 0
    private static ISpecification<Row> DeepSpecification()
    {
        ParameterExpression row = Expression.Parameter(typeof(Row), "r");
        Expression sum = Expression.Constant(0);
        for (int i = 0; i < Depth; i++)
            sum = Expression.Add(sum, Expression.Constant(0));

        return new ExpressionSpecification<Row>(
            Expression.Lambda<Func<Row, bool>>(Expression.Equal(Expression.Property(row, nameof(Row.Id)), sum), row));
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

    [Fact]
    public void On_Of_A_Deep_Specification_On_A_512KB_Thread_Should_Not_Overflow_The_Stack()
    {
        ISpecification<Row> specification = DeepSpecification();
        ISpecification<Parent> mapped = specification.On((Parent p) => p.Row);

        Expression<Func<Parent, bool>>? expression = null;
        OnAThreadOf(512 * 1024, () => expression = mapped.ToExpression());

        expression.ShouldNotBeNull();
        mapped.IsSatisfiedBy(new Parent { Row = new Row { Id = 0 } }).ShouldBeTrue();
        mapped.IsSatisfiedBy(new Parent { Row = new Row { Id = 1 } }).ShouldBeFalse();
    }

    [Fact]
    public void Narrow_Of_A_Deep_Specification_On_A_512KB_Thread_Should_Not_Overflow_The_Stack()
    {
        ISpecification<Row> specification = DeepSpecification();
        ISpecification<DerivedRow> narrowed = specification.Narrow<Row, DerivedRow>();

        Expression<Func<DerivedRow, bool>>? expression = null;
        OnAThreadOf(512 * 1024, () => expression = narrowed.ToExpression());

        expression.ShouldNotBeNull();
        narrowed.IsSatisfiedBy(new DerivedRow { Id = 0 }).ShouldBeTrue();
        narrowed.IsSatisfiedBy(new DerivedRow { Id = 2 }).ShouldBeFalse();
    }
}
