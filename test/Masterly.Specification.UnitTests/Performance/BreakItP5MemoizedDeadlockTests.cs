using System.Linq.Expressions;
using Shouldly;

namespace Masterly.Specification.UnitTests;

/// <summary>
/// Break-it pass 5, BI-5.5 at its root: two memoized specifications that evaluate each other, first
/// asked about the same object on two threads at once. Each thread holds its own memo while it waits
/// for the other's, so they must not wait on each other's lock.
/// </summary>
public class BreakItP5MemoizedDeadlockTests
{
    private sealed class Box;

    // Asks the other specification while it evaluates; the barrier makes both threads start their own
    // memo before either asks the other's. A call made while this thread is already inside one of these
    // specifications answers at once, which ends the mutual recursion.
    private sealed class AsksTheOther(Func<ISpecification<Box>> other, Barrier barrier) : Specification<Box>
    {
        [ThreadStatic]
        private static bool t_inside;

        public override bool IsSatisfiedBy(Box obj)
        {
            if (t_inside)
                return true;

            t_inside = true;
            try
            {
                barrier.SignalAndWait(TimeSpan.FromSeconds(5));
                return other().IsSatisfiedBy(obj);
            }
            finally
            {
                t_inside = false;
            }
        }

        public override Expression<Func<Box, bool>> ToExpression() => _ => true;
    }

    [Fact]
    public void Two_Memoized_Specifications_That_Evaluate_Each_Other_Should_Not_Deadlock()
    {
        Barrier barrier = new(2);
        ISpecification<Box>? first = null;
        ISpecification<Box>? second = null;
        first = new AsksTheOther(() => second!, barrier).Memoized();
        second = new AsksTheOther(() => first!, barrier).Memoized();
        Box box = new();

        bool firstResult = false;
        bool secondResult = false;
        Thread one = new(() => firstResult = first.IsSatisfiedBy(box)) { IsBackground = true };
        Thread two = new(() => secondResult = second.IsSatisfiedBy(box)) { IsBackground = true };
        one.Start();
        two.Start();

        bool finished = one.Join(TimeSpan.FromSeconds(15)) & two.Join(TimeSpan.FromSeconds(15));

        finished.ShouldBeTrue("the two memoized specifications waited for each other");
        firstResult.ShouldBeTrue();
        secondResult.ShouldBeTrue();
        first.IsSatisfiedBy(box).ShouldBeTrue();
        second.IsSatisfiedBy(box).ShouldBeTrue();
    }
}
