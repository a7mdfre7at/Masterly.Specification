using System.Linq.Expressions;
using Shouldly;

namespace Masterly.Specification.UnitTests;

/// <summary>
/// break-it pass 6, area logic-p5-fixes: Trace of one long condition, the shape of BreakItP5DeepLeafTests.
/// Pass 5 guarded SpanCallNormalizer.Visit and the formatter, but SpecificationNode.Compile also calls
/// SpanCallNormalizer.ProducesRefStruct, whose RefStructFinder is another ExpressionVisitor with no guard,
/// and it runs on the caller's stack for every traced condition. The overflow kills the test host.
/// Run one test at a time.
/// </summary>
public class BreakItP6LongConditionTests
{
    // The depth BreakItP5DeepLeafTests uses.
    private const int Operands = 5000;

    private sealed class Row
    {
        public int Id { get; set; }
    }

    private static readonly Row One = new() { Id = 1 };

    // r => r.Id == 0 | r.Id == 1 | r.Id == 2 ... (BreakItP5DeepLeafTests.IdIsOneOf)
    private static ISpecification<Row> IdIsOneOf(int count)
    {
        ParameterExpression row = Expression.Parameter(typeof(Row), "r");
        Expression id = Expression.Property(row, nameof(Row.Id));
        Expression body = Expression.Equal(id, Expression.Constant(0));
        for (int i = 1; i < count; i++)
            body = Expression.Or(body, Expression.Equal(id, Expression.Constant(i)));

        return Spec.Where(Expression.Lambda<Func<Row, bool>>(body, row));
    }

    // A thread with the 512 KB stack that 64-bit IIS gives its threads, as BreakItP5FirstEvaluationStackTests uses.
    private static TResult OnA512KbThread<TResult>(Func<TResult> call)
    {
        TResult result = default!;
        Exception? failure = null;
        Thread thread = new(() =>
        {
            try
            {
                result = call();
            }
            catch (Exception exception)
            {
                failure = exception;
            }
        }, 512 * 1024);
        thread.Start();
        thread.Join();
        failure.ShouldBeNull();
        return result;
    }

    // Control: on that thread the condition evaluates and is described (what pass 5 fixed), and a shorter one is traced.
    [Fact]
    public void Control_The_Condition_Evaluates_And_Is_Described_On_A_512KB_Thread()
    {
        ISpecification<Row> spec = IdIsOneOf(Operands);

        OnA512KbThread(() => spec.IsSatisfiedBy(One)).ShouldBeTrue();
        OnA512KbThread(() => spec.Evaluate(One).IsSatisfied).ShouldBeTrue();
        OnA512KbThread(() => spec.Describe()).ShouldNotBeEmpty();
        OnA512KbThread(() => IdIsOneOf(1000).Trace(One).IsSatisfied).ShouldBeTrue();
    }

    [Fact]
    public void Trace_Of_A_Long_Condition_On_A_512KB_Thread_Should_Not_Overflow_The_Stack()
    {
        ISpecification<Row> spec = IdIsOneOf(Operands);

        OnA512KbThread(() => spec.Trace(One).IsSatisfied).ShouldBeTrue();
    }

    // The guard clause traces a failed specification to list the reasons in its exception.
    [Fact]
    public void EnsureSatisfiedBy_Of_A_Long_Condition_On_A_512KB_Thread_Should_Throw_Instead_Of_Overflowing_The_Stack()
    {
        ISpecification<Row> spec = IdIsOneOf(Operands);
        Row none = new() { Id = -1 };

        OnA512KbThread(() =>
        {
            try
            {
                spec.EnsureSatisfiedBy(none);
                return "satisfied";
            }
            catch (SpecificationNotSatisfiedException)
            {
                return "threw";
            }
        }).ShouldBe("threw");
    }

    // On a thread of the default size the limit is about 8,000 operands.
    [Fact]
    public void Trace_Of_A_Condition_Of_10000_Operands_Should_Not_Overflow_The_Stack()
    {
        ISpecification<Row> spec = IdIsOneOf(10000);
        spec.IsSatisfiedBy(One).ShouldBeTrue();

        spec.Trace(One).IsSatisfied.ShouldBeTrue();
    }
}
