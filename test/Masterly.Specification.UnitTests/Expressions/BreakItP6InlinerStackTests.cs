using System.Linq.Expressions;
using Shouldly;

namespace Masterly.Specification.UnitTests;

/// <summary>
/// break-it pass 6, area logic-p5-fixes: pass 5 guarded ExpressionSimplifier.SimplifyBoolean, but
/// ExpressionSimplifier.Simplify first runs CapturedValueInliner.Inline over the whole expression, and the
/// tree builder does the same for every specification it decomposes from its expression. The inliner is an
/// ExpressionVisitor with no stack guard, so it recurses once per operand of a long chain on the caller's
/// stack. The sizes are the ones BreakItP5FirstEvaluationStackTests uses. The overflow kills the test host.
/// Run one test at a time.
/// </summary>
public class BreakItP6InlinerStackTests
{
    private const int Operands = 20000;

    private sealed class Row
    {
        public int Id { get; set; }
    }

    private static readonly Row One = new() { Id = 1 };

    private static ISpecification<Row> AnyOf(int count) =>
        Specifications.AnyOf(Enumerable.Range(0, count).Select(id => Spec.Where<Row>(r => r.Id == id)).ToList());

    // One expression: r => r.Id != -1 && r.Id != -2 && ... (a filter a predicate builder produces).
    private static ISpecification<Row> IdIsNoneOf(int count)
    {
        ParameterExpression row = Expression.Parameter(typeof(Row), "r");
        Expression id = Expression.Property(row, nameof(Row.Id));
        Expression body = Expression.NotEqual(id, Expression.Constant(-1));
        for (int i = 2; i <= count; i++)
            body = Expression.AndAlso(body, Expression.NotEqual(id, Expression.Constant(-i)));

        return Spec.Where(Expression.Lambda<Func<Row, bool>>(body, row));
    }

    private static TResult OnA512KbThread<TResult>(Func<TResult> call)
    {
        TResult result = default!;
        Thread thread = new(() => result = call(), 512 * 1024);
        thread.Start();
        thread.Join();
        return result;
    }

    // Control: both specifications evaluate, and AnyOf is traced (what pass 5 fixed).
    [Fact]
    public void Control_The_Chains_Evaluate()
    {
        AnyOf(Operands).IsSatisfiedBy(One).ShouldBeTrue();
        AnyOf(Operands).Trace(One).IsSatisfied.ShouldBeTrue();
        IdIsNoneOf(Operands).IsSatisfiedBy(One).ShouldBeTrue();
        IdIsNoneOf(Operands).Evaluate(One).IsSatisfied.ShouldBeTrue();
    }

    [Fact]
    public void Simplify_Of_A_Long_Chain_Should_Not_Overflow_The_Stack()
    {
        AnyOf(Operands).Simplify().ShouldNotBeNull();
    }

    [Fact]
    public void Simplify_Of_A_Long_Chain_On_A_512KB_Thread_Should_Not_Overflow_The_Stack()
    {
        // The size of First_IsSatisfiedBy_On_A_512KB_Thread_Should_Not_Overflow_The_Stack.
        ISpecification<Row> spec = AnyOf(8000);

        OnA512KbThread(() => spec.Simplify()).ShouldNotBeNull();
    }

    [Fact]
    public void Trace_Of_A_Long_Expression_Should_Not_Overflow_The_Stack()
    {
        IdIsNoneOf(Operands).Trace(One).IsSatisfied.ShouldBeTrue();
    }

    [Fact]
    public void Describe_Of_A_Long_Expression_Should_Not_Overflow_The_Stack()
    {
        IdIsNoneOf(Operands).Describe().ShouldContain(" AND ");
    }

    [Fact]
    public void Trace_Of_A_Long_Expression_On_A_512KB_Thread_Should_Not_Overflow_The_Stack()
    {
        ISpecification<Row> spec = IdIsNoneOf(8000);

        OnA512KbThread(() => spec.Trace(One).IsSatisfied).ShouldBeTrue();
    }

    // Two specifications built separately, so the comparison cannot stop at reference equality.
    [Fact]
    public void IsStructurallyEqualTo_Of_Two_Long_Chains_Should_Not_Overflow_The_Stack()
    {
        AnyOf(Operands).IsStructurallyEqualTo(AnyOf(Operands)).ShouldBeTrue();
    }
}
