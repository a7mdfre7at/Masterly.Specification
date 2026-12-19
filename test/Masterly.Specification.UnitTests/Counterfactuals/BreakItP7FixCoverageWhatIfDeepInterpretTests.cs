using System.Linq.Expressions;
using System.Reflection;
using Shouldly;

namespace Masterly.Specification.UnitTests;

/// <summary>
/// break-it P7 fix coverage (BI-7.21): the what-if engine's other compilations of a very deep tree, a peer conversion
/// and a leaf that still holds a span, run on a stack sized for the depth of the tree, so they finish while every
/// pool worker is busy. The class caps the process-wide pool, so it runs alone (IsolatedTestCollectionFactory).
/// Harness copied from BreakItP7WhatIfVeryDeepOperandCappedPoolTests.
/// </summary>
public class BreakItP7FixCoverageWhatIfDeepInterpretTests
{
    private const int Depth = 400_000;

    private static readonly TimeSpan Allowed = TimeSpan.FromSeconds(60);

    private sealed class Row
    {
        public long Big { get; set; }
        public int Small { get; set; }
        public string Name { get; set; } = "";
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

    // r.Big == (long)(int)(long)(int)...r.Small: the engine interprets the conversion to offer r.Small's value to r.Big.
    [Fact]
    public void HowToSatisfy_Of_A_Very_Deeply_Converted_Peer_Should_Finish_While_The_Pool_Is_Busy()
    {
        ParameterExpression r = Expression.Parameter(typeof(Row), "r");
        Expression small = Expression.Property(r, nameof(Row.Small));
        for (int i = 0; i < Depth / 2; i++)
            small = Expression.Convert(Expression.Convert(small, typeof(long)), typeof(int));

        ISpecification<Row> spec = Spec.Where(Expression.Lambda<Func<Row, bool>>(
            Expression.Equal(Expression.Property(r, nameof(Row.Big)), Expression.Convert(small, typeof(long))), r));
        CounterfactualResult? result = null;

        FinishesWhileThePoolIsBusy(() => result = spec.HowToSatisfy(new Row { Big = 7, Small = 3 })).ShouldBeTrue();

        result!.IsAchievable.ShouldBeTrue();
    }

    // r.Name.AsSpan().IndexOf('a') == 0 + 0 + ... + 0: the leaf still holds a span, so it is compiled, not interpreted.
    [Fact]
    public void HowToSatisfy_Of_A_Very_Deep_Span_Leaf_Should_Finish_While_The_Pool_Is_Busy()
    {
        ParameterExpression r = Expression.Parameter(typeof(Row), "r");
        MethodInfo asSpan = typeof(MemoryExtensions).GetMethod(nameof(MemoryExtensions.AsSpan), [typeof(string)])!;
        MethodInfo indexOf = typeof(MemoryExtensions).GetMethods()
            .Single(m => m.Name == nameof(MemoryExtensions.IndexOf) && m.IsGenericMethodDefinition && m.GetParameters() is [{ } span, { } value]
                && span.ParameterType.IsGenericType && span.ParameterType.GetGenericTypeDefinition() == typeof(ReadOnlySpan<>)
                && value.ParameterType.IsGenericParameter)
            .MakeGenericMethod(typeof(char));
        Expression sum = Expression.Constant(0);
        for (int i = 0; i < Depth; i++)
            sum = Expression.Add(sum, Expression.Constant(0));

        Expression index = Expression.Call(indexOf, Expression.Call(asSpan, Expression.Property(r, nameof(Row.Name))), Expression.Constant('a'));
        ISpecification<Row> spec = Spec.Where(Expression.Lambda<Func<Row, bool>>(Expression.Equal(index, sum), r));
        CounterfactualResult? result = null;

        FinishesWhileThePoolIsBusy(() => result = spec.HowToSatisfy(new Row { Name = "bab" })).ShouldBeTrue();

        result.ShouldNotBeNull().IsAlreadyAchieved.ShouldBeFalse();
    }
}
