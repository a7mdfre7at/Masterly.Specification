using System.Linq.Expressions;
using Shouldly;

namespace Masterly.Specification.UnitTests;

// The tests below cap the process-wide thread pool, so their class runs alone, after every parallel collection.
[CollectionDefinition(nameof(BreakItFollowup2WhatIfCappedPoolCollection), DisableParallelization = true)]
public sealed class BreakItFollowup2WhatIfCappedPoolCollection;

/// <summary>
/// Break-it follow-up FW5: a comparison whose closed operand is thousands of levels deep (r.Id == 0 + 0 + ... + 0)
/// is evaluated by the what-if engine while it collects candidate values. Compiling that operand on the caller's
/// stack lets the expression compiler's own stack guard continue on the thread pool, so the call cannot finish
/// while every pool worker is busy. The same holds for a member converted thousands of times (the peer conversion).
/// Harness copied from BreakItP6SaturatedPoolTests.
/// </summary>
[Collection(nameof(BreakItFollowup2WhatIfCappedPoolCollection))]
public class BreakItFollowup2WhatIfCappedPoolTests
{
    private const int Depth = 20_000;

    // Deep enough for the compiler to need more than 1 MB, shallow enough to be rebuilt on a 1 MB stack.
    private const int Conversions = 3_000;

    private static readonly TimeSpan Allowed = TimeSpan.FromSeconds(60);

    private sealed class Row
    {
        public int Id { get; set; }
        public long Big { get; set; }
        public int Small { get; set; }
        public DateTime Due { get; set; }
    }

    private static ISpecification<Row> DeepId()
    {
        Expression sum = Expression.Constant(0);
        for (int i = 0; i < Depth; i++)
            sum = Expression.Add(sum, Expression.Constant(0));

        ParameterExpression r = Expression.Parameter(typeof(Row), "r");
        return Spec.Where(Expression.Lambda<Func<Row, bool>>(Expression.Equal(Expression.Property(r, nameof(Row.Id)), sum), r));
    }

    // r.Big == (long)(int)(long)(int)...r.Small
    private static ISpecification<Row> DeeplyConvertedPeer()
    {
        ParameterExpression r = Expression.Parameter(typeof(Row), "r");
        Expression small = Expression.Property(r, nameof(Row.Small));
        for (int i = 0; i < Conversions; i++)
            small = Expression.Convert(Expression.Convert(small, typeof(long)), typeof(int));

        return Spec.Where(Expression.Lambda<Func<Row, bool>>(
            Expression.Equal(Expression.Property(r, nameof(Row.Big)), Expression.Convert(small, typeof(long))), r));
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
    public void HowToSatisfy_Of_A_Deep_Operand_Should_Finish_While_The_Pool_Is_Busy()
    {
        ISpecification<Row> spec = DeepId();
        CounterfactualResult? result = null;

        FinishesWhileThePoolIsBusy(() => result = spec.HowToSatisfy(new Row { Id = 5 })).ShouldBeTrue();

        result!.Alternatives[0].Changes.ShouldHaveSingleItem().Member.ShouldBe(nameof(Row.Id));
    }

    [Fact]
    public void HowToViolate_Of_A_Deep_Operand_Should_Finish_While_The_Pool_Is_Busy()
    {
        ISpecification<Row> spec = DeepId();
        CounterfactualResult? result = null;

        FinishesWhileThePoolIsBusy(() => result = spec.HowToViolate(new Row { Id = 0 })).ShouldBeTrue();

        result!.IsAchievable.ShouldBeTrue();
    }

    [Fact]
    public void NearMisses_Of_A_Deep_Operand_Should_Finish_While_The_Pool_Is_Busy()
    {
        ISpecification<Row> spec = DeepId();
        List<NearMiss<Row>>? misses = null;

        FinishesWhileThePoolIsBusy(() => misses = new[] { new Row { Id = 5 } }.NearMisses(spec).ToList()).ShouldBeTrue();

        misses.ShouldHaveSingleItem();
    }

    [Fact]
    public void HowToComply_Of_A_Deep_Operand_Should_Finish_While_The_Pool_Is_Busy()
    {
        Policy<Row> policy = Policy.For<Row>().Require(DeepId(), "Id must be zero");
        CounterfactualResult? result = null;

        FinishesWhileThePoolIsBusy(() => result = policy.HowToComply(new Row { Id = 5 })).ShouldBeTrue();

        result!.IsAchievable.ShouldBeTrue();
    }

    [Fact]
    public void HowToSatisfy_Of_A_Deeply_Converted_Peer_Should_Finish_While_The_Pool_Is_Busy()
    {
        ISpecification<Row> spec = DeeplyConvertedPeer();
        CounterfactualResult? result = null;

        FinishesWhileThePoolIsBusy(() => result = spec.HowToSatisfy(new Row { Big = 7, Small = 3 })).ShouldBeTrue();

        result!.IsAchievable.ShouldBeTrue();
    }

    // Time travel compiles every delegate on the large stack already (BI-6.24); this pins it for the deep operand.
    [Fact]
    public void Control_Timeline_Of_A_Deep_Operand_Finishes_While_The_Pool_Is_Busy()
    {
        ISpecification<Row> spec = DeepId().And(Spec.Where<Row>(r => r.Due > DateTime.UtcNow));
        DateTimeOffset from = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
        Row row = new() { Id = 0, Due = new DateTime(2026, 1, 1, 12, 0, 0, DateTimeKind.Utc) };
        SpecificationTimeline? timeline = null;

        FinishesWhileThePoolIsBusy(() => timeline = spec.Timeline(row, from, from.AddDays(1))).ShouldBeTrue();

        timeline!.Changes.ShouldHaveSingleItem();
    }
}
