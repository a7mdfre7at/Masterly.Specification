using Shouldly;

namespace Masterly.Specification.UnitTests;

// The tests below cap the process-wide thread pool, so their class runs alone, after every parallel collection.
[CollectionDefinition(nameof(BreakItP6CappedPoolCollection), DisableParallelization = true)]
public sealed class BreakItP6CappedPoolCollection;

/// <summary>
/// Break-it pass 6, area what-if-p5-fixes: the time-travel engine still compiles every clock-reading comparison
/// on the caller's thread with the BCL compiler (TimeTravelEngine.cs:61). The count comparison of AtLeast /
/// AtMost / Exactly is one such comparison, as deep as the composite has children. Harness copied from
/// BreakItP5EngineCappedPoolTests.
/// </summary>
[Collection(nameof(BreakItP6CappedPoolCollection))]
public class BreakItP6CappedPoolTests
{
    private static readonly int Children = int.Parse(Environment.GetEnvironmentVariable("BI_P6_CHILDREN") ?? "5000");

    private sealed class Row
    {
        public int Id { get; set; }
        public DateTime Due { get; set; }
    }

    private static List<ISpecification<Row>> Leaves(int count) =>
    [
        Spec.Where<Row>(r => r.Due <= DateTime.UtcNow),
        .. Enumerable.Range(0, count - 1).Select(id => Spec.Where<Row>(r => r.Id == id))
    ];

    private static (int Finished, int Callers, long Queued) CallOnEveryPoolThread(Action call)
    {
        ThreadPool.GetMinThreads(out int minWorkers, out int minIo);
        ThreadPool.GetMaxThreads(out int maxWorkers, out int maxIo);
        int workers = Environment.ProcessorCount;
        ThreadPool.SetMinThreads(workers, minIo).ShouldBeTrue();
        ThreadPool.SetMaxThreads(workers, maxIo).ShouldBeTrue();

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
            queued = ThreadPool.PendingWorkItemCount;
        }
        finally
        {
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

    private static readonly DateTimeOffset From = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Control_Timeline_Of_AnyOf_Over_The_Same_Children_Completes_On_A_Capped_Pool()
    {
        ISpecification<Row> anyOf = Specifications.AnyOf(Leaves(Children));

        (int finished, int callers, long queued) = CallOnEveryPoolThread(() =>
            anyOf.Timeline(new Row { Id = -1, Due = new DateTime(2026, 1, 1, 12, 0, 0) }, From, From.AddDays(1)));

        finished.ShouldBe(callers, Within(queued));
    }

    [Fact]
    public void Control_IsSatisfiedBy_And_Compile_Of_AtLeast_Complete_On_A_Capped_Pool()
    {
        ISpecification<Row> atLeast = Specifications.AtLeast(1, Leaves(Children));

        (int finished, int callers, long queued) = CallOnEveryPoolThread(() =>
        {
            atLeast.IsSatisfiedBy(new Row { Id = -1 });
            atLeast.Compile()(new Row { Id = -1 });
        });

        finished.ShouldBe(callers, Within(queued));
    }

    [Fact]
    public void Timeline_Of_AtLeast_Should_Complete_On_A_Capped_Pool()
    {
        ISpecification<Row> atLeast = Specifications.AtLeast(1, Leaves(Children));

        (int finished, int callers, long queued) = CallOnEveryPoolThread(() =>
            atLeast.Timeline(new Row { Id = -1, Due = new DateTime(2026, 1, 1, 12, 0, 0) }, From, From.AddDays(1)));

        finished.ShouldBe(callers, Within(queued));
    }

    [Fact]
    public void NextChange_Of_AtLeast_Should_Complete_On_A_Capped_Pool()
    {
        ISpecification<Row> atLeast = Specifications.AtLeast(1, Leaves(Children));

        (int finished, int callers, long queued) = CallOnEveryPoolThread(() =>
            atLeast.NextChange(new Row { Id = -1, Due = DateTime.UtcNow.AddHours(1) }, TimeSpan.FromDays(1)));

        finished.ShouldBe(callers, Within(queued));
    }
}

/// <summary>
/// The same defect seen from one caller: every worker of the capped pool is busy with other work (blocked),
/// and a single call is made from a thread of its own. A call that needs a pool thread cannot finish.
/// </summary>
[Collection(nameof(BreakItP6CappedPoolCollection))]
public class BreakItP6SaturatedPoolTests
{
    private static readonly int Children = int.Parse(Environment.GetEnvironmentVariable("BI_P6_CHILDREN") ?? "5000");

    private sealed class Row
    {
        public int Id { get; set; }
        public DateTime Due { get; set; }
    }

    // A named rule written as a class over a composite: the tree builder sees one leaf holding the count comparison.
    private sealed class EnoughRules(IEnumerable<ISpecification<Row>> rules) : Specification<Row>
    {
        private readonly ISpecification<Row> _inner = Specifications.AtLeast(1, rules);

        public override System.Linq.Expressions.Expression<Func<Row, bool>> ToExpression() => _inner.ToExpression();
    }

    private static List<ISpecification<Row>> Leaves(int count) =>
    [
        Spec.Where<Row>(r => r.Due <= DateTime.UtcNow),
        .. Enumerable.Range(0, count - 1).Select(id => Spec.Where<Row>(r => r.Id == id))
    ];

    // Returns whether the call finished within the time allowed while every pool worker was busy.
    private static bool FinishesWhileThePoolIsBusy(Action call, TimeSpan allowed)
    {
        ThreadPool.GetMinThreads(out int minWorkers, out int minIo);
        ThreadPool.GetMaxThreads(out int maxWorkers, out int maxIo);
        int workers = Environment.ProcessorCount;
        ThreadPool.SetMinThreads(workers, minIo).ShouldBeTrue();
        ThreadPool.SetMaxThreads(workers, maxIo).ShouldBeTrue();

        int busy = Thread.CurrentThread.IsThreadPoolThread ? workers - 1 : workers;
        using CountdownEvent ready = new(busy);
        using ManualResetEventSlim release = new();
        Exception? failure = null;
        Thread caller = new(() =>
        {
            try { call(); }
            catch (Exception exception) { failure = exception; }
        });

        try
        {
            for (int i = 0; i < busy; i++)
                ThreadPool.QueueUserWorkItem(_ => { ready.Signal(); release.Wait(); });

            ready.Wait(TimeSpan.FromSeconds(30)).ShouldBeTrue("the workers did not all start");
            caller.Start();
            bool finished = caller.Join(allowed);
            return finished && failure is null ? true : failure is null ? false : throw new InvalidOperationException("the call failed", failure);
        }
        finally
        {
            release.Set();
            ThreadPool.SetMaxThreads(maxWorkers, maxIo);
            ThreadPool.SetMinThreads(minWorkers, minIo);
            caller.Join(TimeSpan.FromSeconds(120));
        }
    }

    private static readonly DateTimeOffset From = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Control_IsSatisfiedBy_Compile_And_Timeline_Of_AnyOf_Finish_While_The_Pool_Is_Busy()
    {
        ISpecification<Row> anyOf = Specifications.AnyOf(Leaves(Children));
        ISpecification<Row> atLeast = Specifications.AtLeast(1, Leaves(Children));
        ISpecification<Row> rule = new EnoughRules(Leaves(Children));

        FinishesWhileThePoolIsBusy(() =>
        {
            anyOf.Timeline(new Row { Id = -1, Due = new DateTime(2026, 1, 1, 12, 0, 0) }, From, From.AddDays(1));
            atLeast.IsSatisfiedBy(new Row { Id = -1 });
            atLeast.Compile()(new Row { Id = -1 });
            rule.IsSatisfiedBy(new Row { Id = -1 });
            atLeast.HowToSatisfy(new Row { Id = -1, Due = DateTime.UtcNow.AddDays(1) }, o => o.Freeze(r => r.Due));
        }, TimeSpan.FromSeconds(60)).ShouldBeTrue();
    }

    [Fact]
    public void Timeline_Of_AtLeast_Should_Finish_While_The_Pool_Is_Busy()
    {
        ISpecification<Row> atLeast = Specifications.AtLeast(1, Leaves(Children));

        FinishesWhileThePoolIsBusy(
            () => atLeast.Timeline(new Row { Id = -1, Due = new DateTime(2026, 1, 1, 12, 0, 0) }, From, From.AddDays(1)),
            TimeSpan.FromSeconds(60)).ShouldBeTrue("Timeline did not return in 60 s while every pool worker was busy");
    }

    [Fact]
    public void Control_HowToSatisfy_Of_A_Class_Based_Rule_Over_AtLeast_Finishes_While_The_Pool_Is_Busy()
    {
        ISpecification<Row> rule = new EnoughRules(Leaves(Children));

        FinishesWhileThePoolIsBusy(
            () => rule.HowToSatisfy(new Row { Id = -1, Due = DateTime.UtcNow.AddDays(1) }, o => o.Freeze(r => r.Due)),
            TimeSpan.FromSeconds(60)).ShouldBeTrue("HowToSatisfy did not return in 60 s while every pool worker was busy");
    }
}
