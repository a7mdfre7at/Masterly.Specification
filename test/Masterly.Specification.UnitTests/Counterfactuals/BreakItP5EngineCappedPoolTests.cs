using Shouldly;

namespace Masterly.Specification.UnitTests;

// The tests below cap the process-wide thread pool, so their class runs alone, after every parallel collection.
[CollectionDefinition(nameof(BreakItP5EngineCappedPoolCollection), DisableParallelization = true)]
public sealed class BreakItP5EngineCappedPoolCollection;

/// <summary>
/// break-it pass 5, area logic-p4-fixes (BI-5.13), copied from BreakItP5CappedPoolTests: Compile(), the
/// time-travel engine and the counterfactual engine compile on the caller's thread with the BCL compiler,
/// which pass 4 moved off the pool only for IsSatisfiedBy and Cached(). The class caps the process-wide pool.
/// </summary>
[Collection(nameof(BreakItP5EngineCappedPoolCollection))]
public class BreakItP5EngineCappedPoolTests
{
    // The size the pass-4 shape tests use (BreakItP4DeepShapeTests.Operands).
    private const int ShapeOperands = 2000;

    // The depth the pass-3 and pass-4 pool tests use (BreakItP4PoolCompileTests.Depth).
    private const int Depth = 5000;

    private sealed class Row
    {
        public int Id { get; set; }
    }

    private static ISpecification<Row> Leaf(int i)
    {
        int id = -i - 1;
        return Spec.Where<Row>(r => r.Id != id);
    }

    // What the fluent builder produces: ((a OR b) AND c) OR d ...
    private static ISpecification<Row> AlternatingChain(int operands)
    {
        ISpecification<Row> spec = Leaf(0);
        for (int i = 1; i < operands; i++)
            spec = i % 2 == 0 ? spec.And(Leaf(i)) : spec.Or(Leaf(i));

        return spec;
    }

    private static ISpecification<Row> AnyOf(int count) =>
        Specifications.AnyOf(Enumerable.Range(0, count).Select(id => Spec.Where<Row>(r => r.Id == id)).ToList());

    // The harness of BreakItP4PoolCompileTests: every worker of the capped pool makes the call at once.
    private static (int Finished, int Callers, long Queued) CallOnEveryPoolThread(Action call)
    {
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
        long queued;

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
            // Lifting the cap lets the pool add the threads the blocked calls are waiting for.
            ThreadPool.SetMaxThreads(maxWorkers, maxIo);
            ThreadPool.SetMinThreads(Math.Max(minWorkers, workers * 3), minIo);
        }

        int finishedInTime = Volatile.Read(ref finished);
        done.Wait(TimeSpan.FromSeconds(120));
        ThreadPool.SetMinThreads(minWorkers, minIo);
        return (finishedInTime, callers, queued);
    }

    private static string Within(long queued) =>
        "calls that returned within 15 s on a pool capped at " + Environment.ProcessorCount
        + " threads (work items the blocked calls queued to the pool: " + queued + ")";

    // Control: the first IsSatisfiedBy of the same chains completes on the capped pool (what pass 4 fixed).
    [Fact]
    public void Control_First_IsSatisfiedBy_Completes_On_A_Capped_Pool()
    {
        ISpecification<Row> chain = AlternatingChain(ShapeOperands);
        (int finished, int callers, long queued) = CallOnEveryPoolThread(() => chain.IsSatisfiedBy(new Row { Id = 1 }));
        finished.ShouldBe(callers, Within(queued));

        ISpecification<Row> anyOf = AnyOf(Depth);
        (finished, callers, queued) = CallOnEveryPoolThread(() => anyOf.IsSatisfiedBy(new Row { Id = 1 }));
        finished.ShouldBe(callers, Within(queued));
    }

    [Fact]
    public void Compile_Of_A_Long_Chain_Should_Complete_On_A_Capped_Pool()
    {
        ISpecification<Row> anyOf = AnyOf(Depth);

        (int finished, int callers, long queued) = CallOnEveryPoolThread(() => anyOf.Compile()(new Row { Id = 1 }));

        finished.ShouldBe(callers, Within(queued));
    }

    [Fact]
    public void Timeline_Of_A_Long_Chain_Should_Complete_On_A_Capped_Pool()
    {
        ISpecification<Row> anyOf = AnyOf(Depth);
        DateTimeOffset from = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

        (int finished, int callers, long queued) =
            CallOnEveryPoolThread(() => anyOf.Timeline(new Row { Id = 1 }, from, from.AddDays(1)));

        finished.ShouldBe(callers, Within(queued));
    }

    [Fact]
    public void HowToViolate_Of_A_Long_Chain_Should_Complete_On_A_Capped_Pool()
    {
        ISpecification<Row> anyOf = AnyOf(Depth);

        (int finished, int callers, long queued) = CallOnEveryPoolThread(() => anyOf.HowToViolate(new Row { Id = 1 }));

        finished.ShouldBe(callers, Within(queued));
    }
}
