using System.Linq.Expressions;
using Shouldly;

namespace Masterly.Specification.UnitTests;

/// <summary>break-it follow-ups, composition lane (FC6, composition Low F8): a published memoized result must not change. Copied from the pass-6 attacker test BreakItP6MemoizedTests.</summary>
public class BreakItFollowupCompositionMemoizedTests(ITestOutputHelper output)
{
    private sealed class Box
    {
        public volatile bool Flag;
    }

    // Reads the flag, then (on the gated thread only) waits before it returns what it read.
    private sealed class ReadsFlag(ManualResetEventSlim entered, ManualResetEventSlim release) : Specification<Box>
    {
        [ThreadStatic]
        public static bool Gated;

        public int Evaluations;

        public override bool IsSatisfiedBy(Box obj)
        {
            Interlocked.Increment(ref Evaluations);
            bool value = obj.Flag;
            if (Gated)
            {
                entered.Set();
                release.Wait(TimeSpan.FromSeconds(10));
            }

            return value;
        }

        public override Expression<Func<Box, bool>> ToExpression() => b => b.Flag;
    }

    private sealed class AsksAbout(ISpecification<Box> other, Box subject) : Specification<Box>
    {
        public override bool IsSatisfiedBy(Box obj) => other.IsSatisfiedBy(subject);

        public override Expression<Func<Box, bool>> ToExpression() => _ => true;
    }

    [Fact]
    public void A_Published_Memoized_Result_Should_Not_Change_Afterwards()
    {
        ManualResetEventSlim entered = new(), release = new();
        ReadsFlag inner = new(entered, release);
        ISpecification<Box> memo = inner.Memoized();
        Box box = new();
        ISpecification<Box> outer = new AsksAbout(memo, box).Memoized();

        // A top-level first evaluation: reads false, then is held inside the computation (it holds the memo's lock).
        bool topLevel = true;
        Thread first = new(() => { ReadsFlag.Gated = true; topLevel = memo.IsSatisfiedBy(box); }) { IsBackground = true };
        first.Start();
        entered.Wait(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken).ShouldBeTrue();

        // Meanwhile the object changes and a nested evaluation computes and publishes true.
        box.Flag = true;
        bool nested = outer.IsSatisfiedBy(new Box());
        bool cachedBefore = memo.IsSatisfiedBy(box);

        release.Set();
        first.Join(TimeSpan.FromSeconds(10)).ShouldBeTrue();
        bool cachedAfter = memo.IsSatisfiedBy(box);

        output.WriteLine($"top-level computed {topLevel}, nested computed {nested}, cache answered {cachedBefore} then {cachedAfter}, inner evaluated {inner.Evaluations} times");
        cachedAfter.ShouldBe(cachedBefore, "the memoized answer for one object changed after it had been published and read");
    }
}
