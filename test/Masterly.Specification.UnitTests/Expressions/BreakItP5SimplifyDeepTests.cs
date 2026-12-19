using System.Linq.Expressions;
using Shouldly;

namespace Masterly.Specification.UnitTests;

/// <summary>
/// break-it pass 5, area logic-p4-fixes: Simplify on the long specifications the tree-based features now
/// handle. ExpressionSimplifier.SimplifyBoolean / SimplifyJunction recurse once per change of junction kind
/// with no stack guard, so an alternating chain overflows the stack and kills the test host. Run one test
/// at a time.
/// </summary>
public class BreakItP5SimplifyDeepTests
{
    // The depth the pass-3 and pass-4 pool tests use (BreakItP4PoolCompileTests.Depth).
    private const int Operands = 5000;

    private sealed class Row
    {
        public int Id { get; set; }
    }

    private static readonly Row One = new() { Id = 1 };

    private static ISpecification<Row> Leaf(int i)
    {
        int id = -i - 1;
        return Spec.Where<Row>(r => r.Id != id);
    }

    private static ISpecification<Row> AlternatingChain(int operands)
    {
        ISpecification<Row> spec = Leaf(0);
        for (int i = 1; i < operands; i++)
            spec = i % 2 == 0 ? spec.And(Leaf(i)) : spec.Or(Leaf(i));

        return spec;
    }

    private static ISpecification<Row> AlternatingExpression(int operands)
    {
        ParameterExpression row = Expression.Parameter(typeof(Row), "r");
        Expression id = Expression.Property(row, nameof(Row.Id));
        Expression body = Expression.NotEqual(id, Expression.Constant(-1));
        for (int i = 1; i < operands; i++)
        {
            Expression next = Expression.NotEqual(id, Expression.Constant(-i - 1));
            body = i % 2 == 0 ? Expression.AndAlso(body, next) : Expression.OrElse(body, next);
        }

        return Spec.Where(Expression.Lambda<Func<Row, bool>>(body, row));
    }

    // Control: the chain evaluates, and every tree-based feature handles it.
    [Fact]
    public void Control_The_Chain_Evaluates_And_Is_Described()
    {
        ISpecification<Row> spec = AlternatingChain(Operands);

        spec.IsSatisfiedBy(One).ShouldBeTrue();
        spec.Trace(One).IsSatisfied.ShouldBeTrue();
        spec.Describe().ShouldContain(" OR ");
    }

    // Control: Simplify handles the size the pass-4 shape tests use.
    [Fact]
    public void Control_Simplify_Handles_A_Shorter_Chain()
    {
        AlternatingChain(1000).Simplify().IsSatisfiedBy(One).ShouldBeTrue();
    }

    [Fact]
    public void Simplify_Of_An_Alternating_Chain_Should_Not_Overflow_The_Stack()
    {
        ISpecification<Row> spec = AlternatingChain(Operands);
        spec.IsSatisfiedBy(One).ShouldBeTrue();

        spec.Simplify().IsSatisfiedBy(One).ShouldBeTrue();
    }

    [Fact]
    public void Simplify_Of_An_Alternating_Expression_Should_Not_Overflow_The_Stack()
    {
        ISpecification<Row> spec = AlternatingExpression(Operands);
        spec.IsSatisfiedBy(One).ShouldBeTrue();

        spec.Simplify().IsSatisfiedBy(One).ShouldBeTrue();
    }
}
