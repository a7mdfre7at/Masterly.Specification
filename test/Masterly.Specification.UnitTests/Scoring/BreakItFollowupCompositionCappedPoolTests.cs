using Shouldly;

namespace Masterly.Specification.UnitTests;

// The tests below cap the process-wide thread pool, so their class runs alone, after every parallel collection.
[CollectionDefinition(nameof(BreakItFollowupCompositionCappedPoolCollection), DisableParallelization = true)]
public sealed class BreakItFollowupCompositionCappedPoolCollection;

/// <summary>
/// break-it follow-ups, composition lane (FC7, BI-6.24 follow-up): a scorecard threshold over thousands of criteria
/// is one score comparison as deep as the scorecard has criteria. Score, IsSatisfiedBy and Timeline of it must not
/// compile that comparison on the caller's thread, where the BCL compiler would continue on the thread pool and
/// hang when the pool is capped. The class caps the process-wide pool.
/// </summary>
[Collection(nameof(BreakItFollowupCompositionCappedPoolCollection))]
public class BreakItFollowupCompositionCappedPoolTests
{
    private const int Criteria = 5000;

    private static readonly DateTimeOffset From = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

    private sealed class Row
    {
        public int Id { get; set; }
        public DateTime Due { get; set; }
    }

    // One criterion reads the clock, the others never match the row, so nothing stops the threshold early.
    private static Scorecard<Row> LargeScorecard()
    {
        Scorecard<Row> scorecard = Scorecard.For<Row>().Add(r => r.Due <= DateTime.UtcNow, 1, "Due");
        for (int i = 0; i < Criteria - 1; i++)
        {
            int id = i;
            scorecard.Add(r => r.Id == id, 1, $"Id {id}");
        }

        return scorecard;
    }

    private static Row Subject() => new() { Id = -1, Due = new DateTime(2026, 1, 1, 12, 0, 0) };

    // The harness of BreakItP6CappedPoolTests: every worker of the capped pool makes the call at once.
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

            ready.Wait(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken).ShouldBeTrue("the workers did not all start");
            go.Set();
            done.Wait(TimeSpan.FromSeconds(15), TestContext.Current.CancellationToken);
            queued = ThreadPool.PendingWorkItemCount;
        }
        finally
        {
            ThreadPool.SetMaxThreads(maxWorkers, maxIo);
            ThreadPool.SetMinThreads(Math.Max(minWorkers, workers * 3), minIo);
        }

        int finishedInTime = Volatile.Read(ref finished);
        done.Wait(TimeSpan.FromSeconds(120), TestContext.Current.CancellationToken);
        ThreadPool.SetMinThreads(minWorkers, minIo);
        return (finishedInTime, callers, queued);
    }

    private static string Within(long queued) =>
        "calls that returned within 15 s on a pool capped at " + Environment.ProcessorCount
        + " threads (work items the blocked calls queued to the pool: " + queued + ")";

    [Fact]
    public void Score_And_IsSatisfiedBy_Of_A_Large_Threshold_Should_Complete_On_A_Capped_Pool()
    {
        Scorecard<Row> scorecard = LargeScorecard();
        ISpecification<Row> threshold = scorecard.AtLeast(2);
        ISpecification<Row> composite = threshold.And(Spec.Where<Row>(r => r.Id < 0));

        // Each criterion compiles on first use; do that before the pool is capped.
        scorecard.Score(Subject()).ShouldBe(1);

        (int finished, int callers, long queued) = CallOnEveryPoolThread(() =>
        {
            scorecard.Score(Subject());
            threshold.IsSatisfiedBy(Subject());
            composite.IsSatisfiedBy(Subject());
        });

        finished.ShouldBe(callers, Within(queued));
        threshold.IsSatisfiedBy(Subject()).ShouldBeFalse();
        composite.IsSatisfiedBy(Subject()).ShouldBeFalse();
    }

    [Fact]
    public void Timeline_Of_A_Large_Threshold_Should_Complete_On_A_Capped_Pool()
    {
        ISpecification<Row> threshold = LargeScorecard().AtLeast(1);

        (int finished, int callers, long queued) = CallOnEveryPoolThread(() => threshold.Timeline(Subject(), From, From.AddDays(1)));

        finished.ShouldBe(callers, Within(queued));
        threshold.Timeline(Subject(), From, From.AddDays(1)).Changes.Count.ShouldBe(1);
    }
}
