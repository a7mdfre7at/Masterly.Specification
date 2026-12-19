using System.Linq.Expressions;
using Shouldly;

namespace Masterly.Specification.UnitTests;

// The tests below cap the process-wide thread pool, so their class runs alone.
[CollectionDefinition(nameof(BreakItP7WhatIfVeryDeepOperandCappedPoolCollection), DisableParallelization = true)]
public sealed class BreakItP7WhatIfVeryDeepOperandCappedPoolCollection;

/// <summary>
/// break-it P7 (compile-and-engines): commit 1421155 made the what-if engine compile its predicate through
/// StackGuard.Compile, whose thread is sized to the depth of the tree. The engine's other compilations are still
/// interpreted compiles on StackGuard.RunOnEmptyStack's fixed 16 MB thread: the closed operand of a comparison
/// (CounterfactualEngine.TryEvaluateClosed) and every leaf (CounterfactualEngine.Leaves). For a condition about
/// 200,000 levels deep the interpreter's compiler runs out of those 16 MB and its own stack guard continues on the
/// thread pool, so the search cannot finish while every pool worker is busy. With a free pool the same call takes
/// under a second. Harness copied from BreakItFollowup2WhatIfCappedPoolTests.
/// </summary>
[Collection(nameof(BreakItP7WhatIfVeryDeepOperandCappedPoolCollection))]
public class BreakItP7WhatIfVeryDeepOperandCappedPoolTests
{
    private static readonly TimeSpan Allowed = TimeSpan.FromSeconds(60);

    private sealed class Row
    {
        public int Id { get; set; }
    }

    // r.Id == 0 + 0 + ... + 0
    private static ISpecification<Row> DeepId(int depth)
    {
        Expression sum = Expression.Constant(0);
        for (int i = 0; i < depth; i++)
            sum = Expression.Add(sum, Expression.Constant(0));

        ParameterExpression r = Expression.Parameter(typeof(Row), "r");
        return Spec.Where(Expression.Lambda<Func<Row, bool>>(Expression.Equal(Expression.Property(r, nameof(Row.Id)), sum), r));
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

    [Fact]
    public void HowToSatisfy_Of_An_Operand_400000_Levels_Deep_Should_Finish_While_The_Pool_Is_Busy()
    {
        ISpecification<Row> spec = DeepId(400_000);
        CounterfactualResult? result = null;

        FinishesWhileThePoolIsBusy(() => result = spec.HowToSatisfy(new Row { Id = 5 })).ShouldBeTrue();

        result!.Alternatives[0].Changes.ShouldHaveSingleItem().Member.ShouldBe(nameof(Row.Id));
    }

    [Fact]
    public void HowToViolate_Of_An_Operand_400000_Levels_Deep_Should_Finish_While_The_Pool_Is_Busy()
    {
        ISpecification<Row> spec = DeepId(400_000);
        CounterfactualResult? result = null;

        FinishesWhileThePoolIsBusy(() => result = spec.HowToViolate(new Row { Id = 0 })).ShouldBeTrue();

        result!.IsAchievable.ShouldBeTrue();
    }

    // Control: the same specification compiles and evaluates while the pool is busy.
    [Fact]
    public void Control_IsSatisfiedBy_Of_An_Operand_400000_Levels_Deep_Finishes_While_The_Pool_Is_Busy()
    {
        ISpecification<Row> spec = DeepId(400_000);
        bool result = false;

        FinishesWhileThePoolIsBusy(() => result = spec.IsSatisfiedBy(new Row { Id = 0 })).ShouldBeTrue();

        result.ShouldBeTrue();
    }

    // Control: with a free pool the search finishes at once.
    [Fact]
    public void Control_HowToSatisfy_Of_An_Operand_400000_Levels_Deep_Finishes_On_A_Free_Pool()
    {
        ISpecification<Row> spec = DeepId(400_000);
        CounterfactualResult? result = null;
        Thread caller = new(() => result = spec.HowToSatisfy(new Row { Id = 5 }), 1024 * 1024);
        caller.Start();

        caller.Join(Allowed).ShouldBeTrue();
        result!.Alternatives[0].Changes.ShouldHaveSingleItem().Member.ShouldBe(nameof(Row.Id));
    }

    // Control: at 50,000 levels, the search finishes on a busy pool.
    [Fact]
    public void Control_HowToSatisfy_Of_An_Operand_50000_Levels_Deep_Finishes_While_The_Pool_Is_Busy()
    {
        ISpecification<Row> spec = DeepId(50_000);

        FinishesWhileThePoolIsBusy(() => spec.HowToSatisfy(new Row { Id = 5 })).ShouldBeTrue();
    }
}
