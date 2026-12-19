using System.Linq.Expressions;
using Shouldly;

namespace Masterly.Specification.UnitTests;

/// <summary>
/// break-it P7 fix coverage (BI-7.21): Trace interprets a condition of about 400,000 levels on a stack sized for its
/// depth, so it finishes while every pool worker is busy, as the what-if searches do. The class caps the process-wide
/// pool, so it runs alone (IsolatedTestCollectionFactory). Harness copied from BreakItP7WhatIfVeryDeepOperandCappedPoolTests.
/// </summary>
public class BreakItP7FixCoverageTraceDeepInterpretTests
{
    private static readonly TimeSpan Allowed = TimeSpan.FromSeconds(60);

    private sealed class Row
    {
        public int Id { get; set; }
    }

    // Returns whether the call, made from a thread with a 1 MB stack, finished while every pool worker was busy.
    private static bool FinishesWhileThePoolIsBusy(Action call)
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
        }, 1024 * 1024);

        try
        {
            for (int i = 0; i < busy; i++)
                ThreadPool.QueueUserWorkItem(_ => { ready.Signal(); release.Wait(); });

            ready.Wait(TimeSpan.FromSeconds(30)).ShouldBeTrue("the workers did not all start");
            caller.Start();
            bool finished = caller.Join(Allowed);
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

    // r.Id == 0 + 0 + ... + 0
    [Fact]
    public void Trace_Of_An_Operand_400000_Levels_Deep_Should_Finish_While_The_Pool_Is_Busy()
    {
        Expression sum = Expression.Constant(0);
        for (int i = 0; i < 400_000; i++)
            sum = Expression.Add(sum, Expression.Constant(0));

        ParameterExpression r = Expression.Parameter(typeof(Row), "r");
        ISpecification<Row> spec = Spec.Where(Expression.Lambda<Func<Row, bool>>(Expression.Equal(Expression.Property(r, nameof(Row.Id)), sum), r));
        SpecificationTrace? trace = null;

        FinishesWhileThePoolIsBusy(() => trace = spec.Trace(new Row { Id = 0 })).ShouldBeTrue();

        trace!.Error.ShouldBeNull();
        trace.IsSatisfied.ShouldBeTrue();
    }
}
