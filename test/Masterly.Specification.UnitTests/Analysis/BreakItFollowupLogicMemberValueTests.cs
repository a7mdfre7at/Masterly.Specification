using System.Linq.Expressions;
using Shouldly;

namespace Masterly.Specification.UnitTests;

/// <summary>
/// break-it follow-up FL2: Trace reads the members a condition touches with MemberValueReader, whose PathCollector
/// walked the whole condition recursively with no stack guard. One long condition overflowed the stack there (and
/// killed the test host) after the rest of Trace had handled it. Run one test at a time.
/// </summary>
public class BreakItFollowupLogicMemberValueTests
{
    private sealed class Row
    {
        public int Id { get; set; }
    }

    private static readonly Row One = new() { Id = 1 };

    // r => r.Id == 0 | r.Id == 1 | r.Id == 2 ... (BreakItP6LongConditionTests.IdIsOneOf)
    private static ISpecification<Row> IdIsOneOf(int count)
    {
        ParameterExpression row = Expression.Parameter(typeof(Row), "r");
        Expression id = Expression.Property(row, nameof(Row.Id));
        Expression body = Expression.Equal(id, Expression.Constant(0));
        for (int i = 1; i < count; i++)
            body = Expression.Or(body, Expression.Equal(id, Expression.Constant(i)));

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

    // Control: a condition of the size BreakItP6LongConditionTests traces on a 512 KB thread.
    [Fact]
    public void Control_A_Condition_Of_5000_Operands_Is_Traced_On_A_512KB_Thread()
    {
        ISpecification<Row> spec = IdIsOneOf(5000);

        OnAThreadOf(512 * 1024, () => spec.Trace(One).Values["Id"].ShouldBe(1));
    }

    [Fact]
    public void Trace_Of_A_Condition_Of_20000_Operands_On_A_512KB_Thread_Should_Not_Overflow_The_Stack()
    {
        ISpecification<Row> spec = IdIsOneOf(20000);

        OnAThreadOf(512 * 1024, () => spec.Trace(One).Values["Id"].ShouldBe(1));
    }

    // The integration heal's reproduction, the second Trace of a 10,000-operand condition on a 1 MB thread, crashed in a
    // standalone app; in the test host it fits on the stack, so it is a control here. The 20,000-operand test crashes.
    [Fact]
    public void Control_Tracing_A_Condition_Of_10000_Operands_Twice_On_A_1MB_Thread()
    {
        ISpecification<Row> spec = IdIsOneOf(10000);

        OnAThreadOf(1024 * 1024, () =>
        {
            spec.Trace(One).IsSatisfied.ShouldBeTrue();
            spec.Trace(One).Values["Id"].ShouldBe(1);
        });
    }
}
