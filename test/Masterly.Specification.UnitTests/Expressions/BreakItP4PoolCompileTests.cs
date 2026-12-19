using Shouldly;

namespace Masterly.Specification.UnitTests;

/// <summary>
/// break-it pass 4, area logic-p3-fixes: the first evaluation of a long chain on a capped thread pool.
/// The pass-3 test of the same name evaluates the chain once before it caps the pool, so the workers only
/// compare; here the workers are the first to evaluate. The class caps the process-wide pool: run it alone.
/// </summary>
public class BreakItP4PoolCompileTests
{
    // The depth the pass-3 pool test uses (BreakItP3LogicP2FixesTests.Depth).
    private const int Depth = 5000;

    private sealed class Row
    {
        public int Id { get; set; }
    }

    private static ISpecification<Row> AnyOf(int count) =>
        Specifications.AnyOf(Enumerable.Range(0, count).Select(id => Spec.Where<Row>(r => r.Id == id)).ToList());

    private static (int Finished, int Callers) FirstEvaluationOnEveryPoolThread(Func<ISpecification<Row>, Func<Row, bool>> evaluator, bool evaluateFirst)
    {
        ISpecification<Row> spec = AnyOf(Depth);
        Func<Row, bool> evaluate = evaluator(spec);
        if (evaluateFirst)
            evaluate(new Row { Id = 1 }).ShouldBeTrue();

        ThreadPool.GetMinThreads(out int minWorkers, out int minIo);
        ThreadPool.GetMaxThreads(out int maxWorkers, out int maxIo);
        int workers = Environment.ProcessorCount;
        ThreadPool.SetMinThreads(workers, minIo).ShouldBeTrue();
        ThreadPool.SetMaxThreads(workers, maxIo).ShouldBeTrue();

        // Every worker of the capped pool makes the call, except the one this test may be running on.
        int callers = Thread.CurrentThread.IsThreadPoolThread ? workers - 1 : workers;
        using CountdownEvent ready = new(callers);
        using ManualResetEventSlim go = new();
        CountdownEvent done = new(callers);
        int finished = 0;

        try
        {
            for (int i = 0; i < callers; i++)
            {
                ThreadPool.QueueUserWorkItem(_ =>
                {
                    ready.Signal();
                    go.Wait();
                    try
                    {
                        evaluate(new Row { Id = 2 });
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
        }
        finally
        {
            // Lifting the cap lets the pool add the threads the blocked calls are waiting for.
            ThreadPool.SetMaxThreads(maxWorkers, maxIo);
            ThreadPool.SetMinThreads(Math.Max(minWorkers, workers * 3), minIo);
        }

        int finishedInTime = Volatile.Read(ref finished);
        done.Wait(TimeSpan.FromSeconds(120));
        ThreadPool.SetMinThreads(minWorkers, minIo);
        return (finishedInTime, callers);
    }

    // Control: once the chain has been evaluated, every worker returns at once (what pass 3 fixed).
    [Fact]
    public void Control_IsSatisfiedBy_Completes_On_A_Capped_Pool_After_A_First_Evaluation()
    {
        (int finished, int callers) = FirstEvaluationOnEveryPoolThread(static spec => spec.IsSatisfiedBy, evaluateFirst: true);

        finished.ShouldBe(callers);
    }

    [Fact]
    public void IsSatisfiedBy_Should_Complete_When_Every_Pool_Thread_Is_The_First_To_Evaluate_A_Long_Chain()
    {
        (int finished, int callers) = FirstEvaluationOnEveryPoolThread(static spec => spec.IsSatisfiedBy, evaluateFirst: false);

        finished.ShouldBe(callers, "calls that returned within 15 s on a pool capped at " + Environment.ProcessorCount + " threads");
    }

    [Fact]
    public void Cached_Should_Complete_When_Every_Pool_Thread_Is_The_First_To_Evaluate_A_Long_Chain()
    {
        (int finished, int callers) = FirstEvaluationOnEveryPoolThread(static spec => spec.Cached().IsSatisfiedBy, evaluateFirst: false);

        finished.ShouldBe(callers, "calls that returned within 15 s on a pool capped at " + Environment.ProcessorCount + " threads");
    }
}
