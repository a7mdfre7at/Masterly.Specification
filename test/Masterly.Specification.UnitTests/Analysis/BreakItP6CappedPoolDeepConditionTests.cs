using System.Linq.Expressions;
using Shouldly;

namespace Masterly.Specification.UnitTests;

/// <summary>
/// break-it pass 6, area logic-p5-fixes: Evaluate and Trace of ONE long condition (not a deep tree) on a capped,
/// fully busy thread pool. The shape is the one of BreakItP5DeepLeafTests.
/// SpecificationExplainer.EvaluateCondition compiles every condition with Expression.Compile() on the caller's
/// thread, and SpecificationTrace.EvaluateCondition only moves the compilation of a condition to the large stack
/// when the CALLER's stack is already low (StackGuard.HasSufficientStackForCompiler leaves 64 KB). With a
/// shallow caller and a long condition, the BCL compiler / interpreter runs out of stack inside the condition,
/// its own stack guard queues the rest to the thread pool and waits for it.
/// Every pool thread is busy: a few make the call, the others are blocked as a busy application's would be.
/// The class caps the process-wide pool: run one test per process.
/// </summary>
public class BreakItP6CappedPoolDeepConditionTests
{
    // The depth BreakItP5DeepLeafTests uses.
    private const int Operands = 5000;

    // Trace interprets the condition, which needs less stack per operand than compiling it: the interpreter's
    // guard fires from about 5,500 operands on a pool thread.
    private const int TraceOperands = 6000;

    private sealed class Row
    {
        public int Id { get; set; }
    }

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

    // Caps the pool at its minimum, blocks every worker but three, and makes the call from those three at once.
    private static (int Finished, int Callers, long Queued) CallOnAFullyBusyCappedPool(Action call)
    {
        ThreadPool.GetMinThreads(out int minWorkers, out int minIo);
        ThreadPool.GetMaxThreads(out int maxWorkers, out int maxIo);
        int workers = Environment.ProcessorCount;
        ThreadPool.SetMinThreads(workers, minIo).ShouldBeTrue();
        ThreadPool.SetMaxThreads(workers, maxIo).ShouldBeTrue();

        // Every worker of the capped pool is used, except the one this test may be running on.
        int available = Thread.CurrentThread.IsThreadPoolThread ? workers - 1 : workers;
        int callers = Math.Min(3, available);
        using CountdownEvent ready = new(available);
        using ManualResetEventSlim go = new();
        ManualResetEventSlim release = new();
        CountdownEvent done = new(callers);
        int finished = 0;
        long queued;

        try
        {
            // The rest of the application: workers that are busy with something else.
            for (int i = 0; i < available - callers; i++)
            {
                ThreadPool.QueueUserWorkItem(_ =>
                {
                    ready.Signal();
                    release.Wait();
                });
            }

            for (int i = 0; i < callers; i++)
            {
                ThreadPool.QueueUserWorkItem(_ =>
                {
                    ready.Signal();
                    go.Wait();
                    try
                    {
                        call();
                        Interlocked.Increment(ref finished);
                    }
                    finally
                    {
                        done.Signal();
                    }
                });
            }

            ready.Wait(TimeSpan.FromSeconds(30)).ShouldBeTrue("the workers did not all start");
            go.Set();
            done.Wait(TimeSpan.FromSeconds(15));

            // Work the blocked calls handed to the pool and are waiting for.
            queued = ThreadPool.PendingWorkItemCount;
        }
        finally
        {
            // Freeing the other workers and lifting the cap lets the pool run what the blocked calls wait for.
            release.Set();
            ThreadPool.SetMaxThreads(maxWorkers, maxIo);
            ThreadPool.SetMinThreads(Math.Max(minWorkers, workers * 3), minIo);
        }

        int finishedInTime = Volatile.Read(ref finished);
        done.Wait(TimeSpan.FromSeconds(120));
        ThreadPool.SetMinThreads(minWorkers, minIo);
        return (finishedInTime, callers, queued);
    }

    private static string Within(long queued) =>
        "calls that returned within 15 s on a fully busy pool capped at " + Environment.ProcessorCount
        + " threads (work items the blocked calls queued to the pool: " + queued + ")";

    // Control: IsSatisfiedBy of the same long conditions completes on that pool (what pass 4 fixed).
    [Fact]
    public void Control_IsSatisfiedBy_Of_A_Long_Condition_Completes_On_A_Capped_Pool()
    {
        ISpecification<Row> spec = IdIsOneOf(TraceOperands);

        (int finished, int callers, long queued) = CallOnAFullyBusyCappedPool(() => spec.IsSatisfiedBy(new Row { Id = 1 }));

        finished.ShouldBe(callers, Within(queued));
    }

    // Control: a shorter condition of the same shape is traced and evaluated on that pool.
    [Fact]
    public void Control_Trace_And_Evaluate_Of_A_Shorter_Condition_Complete_On_A_Capped_Pool()
    {
        ISpecification<Row> spec = IdIsOneOf(500);

        (int finished, int callers, long queued) = CallOnAFullyBusyCappedPool(() =>
        {
            spec.Trace(new Row { Id = 1 });
            spec.Evaluate(new Row { Id = 1 });
        });

        finished.ShouldBe(callers, Within(queued));
    }

    [Fact]
    public void Evaluate_Of_A_Long_Condition_Should_Complete_On_A_Capped_Pool()
    {
        ISpecification<Row> spec = IdIsOneOf(Operands);

        (int finished, int callers, long queued) = CallOnAFullyBusyCappedPool(() => spec.Evaluate(new Row { Id = 1 }));

        finished.ShouldBe(callers, Within(queued));
    }

    [Fact]
    public void Trace_Of_A_Long_Condition_Should_Complete_On_A_Capped_Pool()
    {
        ISpecification<Row> spec = IdIsOneOf(TraceOperands);

        (int finished, int callers, long queued) = CallOnAFullyBusyCappedPool(() => spec.Trace(new Row { Id = 1 }));

        finished.ShouldBe(callers, Within(queued));
    }

    // The guard clause traces a failed specification to list the reasons in its exception.
    [Fact]
    public void EnsureSatisfiedBy_Of_A_Failing_Long_Condition_Should_Complete_On_A_Capped_Pool()
    {
        ISpecification<Row> spec = IdIsOneOf(TraceOperands);

        (int finished, int callers, long queued) = CallOnAFullyBusyCappedPool(() =>
        {
            try
            {
                spec.EnsureSatisfiedBy(new Row { Id = -1 });
            }
            catch (SpecificationNotSatisfiedException)
            {
            }
        });

        finished.ShouldBe(callers, Within(queued));
    }
}
