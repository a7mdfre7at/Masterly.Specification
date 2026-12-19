using Shouldly;

namespace Masterly.Specification.UnitTests;

public class PerformanceRegressionTests
{
    private sealed class Box(int value)
    {
        public int Value { get; } = value;
    }

    [Fact]
    public void Statistics_Should_Stay_Consistent_Under_Concurrent_Evaluation()
    {
        InstrumentedSpecification<int> spec = Spec.Where<int>(n => n % 2 == 0).Instrumented();
        bool stop = false;
        bool inconsistent = false;

        Thread reader = new(() =>
        {
            while (!Volatile.Read(ref stop))
            {
                SpecificationStatistics statistics = spec.Statistics;
                if (statistics.Unsatisfied < 0 || statistics.SatisfactionRate is < 0 or > 1)
                    inconsistent = true;
            }
        });
        reader.Start();

        Parallel.For(0, 20_000, n => spec.IsSatisfiedBy(n));
        Volatile.Write(ref stop, true);
        reader.Join();

        inconsistent.ShouldBeFalse();
        spec.Statistics.Evaluations.ShouldBe(20_000);
        spec.Statistics.Satisfied.ShouldBe(10_000);
        spec.Statistics.Unsatisfied.ShouldBe(10_000);
        spec.Statistics.SatisfactionRate.ShouldBe(0.5);
    }

    [Fact]
    public void Memoized_Should_Compute_Each_Object_Once_Under_Concurrent_Evaluation()
    {
        Counter counter = new();
        ISpecification<Box> spec = Spec.Where<Box>(b => counter.Hit() && b.Value > 0).Memoized();
        Box[] boxes = [.. Enumerable.Range(-50, 100).Select(n => new Box(n))];

        bool[][] results = new bool[8][];
        Parallel.For(0, results.Length, i => results[i] = [.. boxes.Select(spec.IsSatisfiedBy)]);

        counter.Hits.ShouldBe(boxes.Length);
        foreach (bool[] run in results)
            run.ShouldBe(boxes.Select(b => b.Value > 0));
    }

    private sealed class Counter
    {
        private int _hits;

        public int Hits => Volatile.Read(ref _hits);

        public bool Hit()
        {
            Interlocked.Increment(ref _hits);
            return true;
        }
    }

    [Fact]
    public void Performance_Extensions_Should_Reject_Null_Arguments()
    {
        Should.Throw<ArgumentNullException>(() => ((ISpecification<Box>)null!).Compile());
        Should.Throw<ArgumentNullException>(() => ((ISpecification<Box>)null!).Memoized());
        Should.Throw<ArgumentNullException>(() => ((ISpecification<Box>)null!).Cached());
    }
}
