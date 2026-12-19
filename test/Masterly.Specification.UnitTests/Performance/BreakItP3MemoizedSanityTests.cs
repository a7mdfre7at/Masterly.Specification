using System.Collections.Concurrent;
using System.Linq.Expressions;
using Shouldly;

namespace Masterly.Specification.UnitTests;

/// <summary>
/// break-it pass 3 sanity checks (expected to pass): Memoized evaluates each object once under
/// concurrency, and the rebuilt combinators do not hand out a stale delegate while the inner flips.
/// </summary>
public class BreakItP3MemoizedSanityTests
{
    private sealed class Item
    {
        public int Value { get; set; }
        public Item? Parent { get; set; }
    }

    private sealed class Counting : Specification<Item>
    {
        public ConcurrentDictionary<Item, int> Calls { get; } = new();

        public override bool IsSatisfiedBy(Item obj)
        {
            Calls.AddOrUpdate(obj, 1, static (_, n) => n + 1);
            Thread.SpinWait(200);
            return obj.Value > 0;
        }

        public override Expression<Func<Item, bool>> ToExpression() => i => i.Value > 0;
    }

    [Fact]
    public void Memoized_Should_Evaluate_Each_Object_Once_Under_Concurrency()
    {
        for (int round = 0; round < 20; round++)
        {
            Counting counting = new();
            ISpecification<Item> memoized = counting.Memoized();
            Item[] items = Enumerable.Range(0, 200).Select(i => new Item { Value = i % 2 }).ToArray();

            Parallel.For(0, 64, new ParallelOptions { MaxDegreeOfParallelism = 16 }, _ =>
            {
                foreach (Item item in items)
                    memoized.IsSatisfiedBy(item).ShouldBe(item.Value > 0);
            });

            counting.Calls.Count.ShouldBe(items.Length);
            counting.Calls.Values.ShouldAllBe(n => n == 1);
        }
    }

    [Fact]
    public void A_Mapped_Specification_Should_Never_Answer_For_A_State_The_Switch_Was_Not_In()
    {
        // The switch only ever goes from off to on. Once a thread has seen it on, no later evaluation
        // may behave as if it were off.
        bool enforce = false;
        ISpecification<Item> positive = Spec.Where<Item>(i => i.Value > 0).OnlyWhen(() => Volatile.Read(ref enforce));
        ISpecification<Item> mapped = positive.On<Item, Item>(i => i.Parent!);
        Item holder = new() { Parent = new Item { Value = 0 } };

        for (int round = 0; round < 200; round++)
        {
            Volatile.Write(ref enforce, false);
            mapped.IsSatisfiedBy(holder).ShouldBeTrue();
            int stale = 0;

            Parallel.For(0, 8, i =>
            {
                if (i == 0)
                    Volatile.Write(ref enforce, true);

                for (int n = 0; n < 200; n++)
                {
                    bool on = Volatile.Read(ref enforce);
                    bool result = mapped.IsSatisfiedBy(holder);
                    if (on && result)
                        Interlocked.Increment(ref stale);
                }
            });

            stale.ShouldBe(0);
        }
    }
}
