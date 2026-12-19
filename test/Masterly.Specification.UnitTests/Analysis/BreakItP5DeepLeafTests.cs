using System.Linq.Expressions;
using Shouldly;

namespace Masterly.Specification.UnitTests;

/// <summary>
/// break-it pass 5, area logic-p4-fixes: one long expression with no library composite in it whose terms are
/// joined with Expression.Or / Expression.And (the non-short-circuit | and &amp;, which many hand-rolled
/// predicate builders use) instead of OrElse / AndAlso. The tree builder does not decompose it, so the whole
/// chain is one condition, and ExpressionFormatter recurses over it with no stack guard. The overflow kills
/// the test host. Run one test at a time.
/// </summary>
public class BreakItP5DeepLeafTests
{
    // The depth the pass-3 and pass-4 pool tests use (BreakItP4PoolCompileTests.Depth).
    private const int Operands = 5000;

    private sealed class Row
    {
        public int Id { get; set; }
    }

    private static readonly Row One = new() { Id = 1 };

    // r => r.Id == 0 | r.Id == 1 | r.Id == 2 ...
    private static ISpecification<Row> IdIsOneOf(int count)
    {
        ParameterExpression row = Expression.Parameter(typeof(Row), "r");
        Expression id = Expression.Property(row, nameof(Row.Id));
        Expression body = Expression.Equal(id, Expression.Constant(0));
        for (int i = 1; i < count; i++)
            body = Expression.Or(body, Expression.Equal(id, Expression.Constant(i)));

        return Spec.Where(Expression.Lambda<Func<Row, bool>>(body, row));
    }

    // Control: the specification is built and evaluates.
    [Fact]
    public void Control_The_Expression_Evaluates()
    {
        ISpecification<Row> spec = IdIsOneOf(Operands);

        spec.IsSatisfiedBy(One).ShouldBeTrue();
        spec.Evaluate(One).IsSatisfied.ShouldBeTrue();
    }

    // Control: a shorter expression of the same shape is traced and described.
    [Fact]
    public void Control_A_Shorter_Expression_Is_Traced_And_Described()
    {
        ISpecification<Row> spec = IdIsOneOf(500);

        spec.Trace(One).IsSatisfied.ShouldBeTrue();
        spec.Describe().ShouldNotBeEmpty();
    }

    [Fact]
    public void Trace_Of_A_Long_Non_Short_Circuit_Expression_Should_Not_Overflow_The_Stack()
    {
        ISpecification<Row> spec = IdIsOneOf(Operands);
        spec.IsSatisfiedBy(One).ShouldBeTrue();

        spec.Trace(One).IsSatisfied.ShouldBeTrue();
    }

    [Fact]
    public void Describe_Of_A_Long_Non_Short_Circuit_Expression_Should_Not_Overflow_The_Stack()
    {
        ISpecification<Row> spec = IdIsOneOf(Operands);
        spec.IsSatisfiedBy(One).ShouldBeTrue();

        spec.Describe().ShouldNotBeEmpty();
    }
}
