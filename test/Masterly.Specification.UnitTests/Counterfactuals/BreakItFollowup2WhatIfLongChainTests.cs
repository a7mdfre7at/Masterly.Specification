using System.Linq.Expressions;
using Shouldly;

namespace Masterly.Specification.UnitTests;

/// <summary>
/// Break-it follow-up to FW5: the what-if engine compiles every closed operand that is not a constant
/// (r.Id == 7 + 0) while it walks the predicate. Deep in a long chain the walk can reach a compile with just
/// enough stack for itself and not for the compiler, whose own guard would then continue on the thread pool.
/// Reaching that band needs a chain that fills the engine's 16 MB stack, which the delegate compiled for the whole
/// predicate cannot survive on a busy pool either, so this pins a long chain of such compiles instead of
/// reproducing the band. Runs in the capped-pool collection.
/// </summary>
[Collection(nameof(BreakItFollowup2WhatIfCappedPoolCollection))]
public class BreakItFollowup2WhatIfLongChainTests
{
    private const int Operands = 5000;

    private sealed class Row
    {
        public int Id { get; set; }
    }

    // r.Id == 0 + 0 || r.Id == 1 + 0 || ...
    private static ISpecification<Row> LongChain()
    {
        ParameterExpression r = Expression.Parameter(typeof(Row), "r");
        return Specifications.AnyOf(Enumerable.Range(0, Operands).Select(id => Spec.Where(Expression.Lambda<Func<Row, bool>>(
            Expression.Equal(Expression.Property(r, nameof(Row.Id)), Expression.Add(Expression.Constant(id), Expression.Constant(0))), r))).ToList());
    }

    // Returns whether the call, made from a thread of its own, finished while every pool worker was busy.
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

    [Fact]
    public void HowToViolate_Of_A_Long_Chain_Of_Closed_Operands_Should_Finish_While_The_Pool_Is_Busy()
    {
        ISpecification<Row> spec = LongChain();
        CounterfactualResult? result = null;

        FinishesWhileThePoolIsBusy(() => result = spec.HowToViolate(new Row { Id = 3 }), TimeSpan.FromSeconds(60)).ShouldBeTrue();

        result!.IsAchievable.ShouldBeTrue();
    }
}
