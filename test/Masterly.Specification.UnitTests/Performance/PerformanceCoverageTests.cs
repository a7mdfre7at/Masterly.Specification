using System.Globalization;
using System.Linq.Expressions;
using Shouldly;

namespace Masterly.Specification.UnitTests;

public class PerformanceCoverageTests
{
    private sealed class Person(int age)
    {
        public int Age { get; } = age;
    }

    private sealed class Probe
    {
        public int Calls { get; private set; }

        public bool Check(Person? person)
        {
            Calls++;
            return person is null || person.Age >= 18;
        }
    }

    private static readonly ISpecification<Person> Adult = Spec.Where<Person>(p => p.Age >= 18);

    [Fact]
    public void Memoized_Should_Evaluate_A_Null_Object_Every_Time_Without_Caching()
    {
        Probe probe = new();
        ISpecification<Person> spec = Spec.Where<Person>(p => probe.Check(p)).Memoized();

        spec.IsSatisfiedBy(null!).ShouldBeTrue();
        spec.IsSatisfiedBy(null!).ShouldBeTrue();

        probe.Calls.ShouldBe(2);
    }

    [Fact]
    public void Memoized_Should_Evaluate_The_Same_Object_Once()
    {
        Probe probe = new();
        ISpecification<Person> spec = Spec.Where<Person>(p => probe.Check(p)).Memoized();
        Person child = new(10);

        spec.IsSatisfiedBy(child).ShouldBeFalse();
        spec.IsSatisfiedBy(child).ShouldBeFalse();
        spec.IsSatisfiedBy(new Person(20)).ShouldBeTrue();

        probe.Calls.ShouldBe(2);
    }

    [Fact]
    public void Memoized_Should_Expose_The_Inner_Expression()
    {
        Expression<Func<Person, bool>> expression = Adult.ToExpression();

        Adult.Memoized().ToExpression().ShouldBeSameAs(expression);
        new[] { new Person(5), new Person(40) }.AsQueryable().Where(Adult.Memoized().ToExpression())
            .Select(p => p.Age).ShouldBe([40]);
    }

    [Fact]
    public void Wrappers_Should_Keep_The_Names_Beneath_Them_In_The_Tree()
    {
        ISpecification<Person> named = Adult.Named("Adult");
        ISpecification<Person> young = Spec.Where<Person>(p => p.Age < 65);

        // Without reaching through the wrapper the tree would fall back to the expression, "Age >= 18".
        young.And(named.Memoized()).Describe().ShouldBe("Age < 65 AND Adult");
        young.And(named.Instrumented()).Describe().ShouldBe("Age < 65 AND Adult");
        young.And(named.Cached()).Describe().ShouldBe("Age < 65 AND Adult");
        young.And(Adult.Memoized()).Describe().ShouldBe("Age < 65 AND Age >= 18");
    }

    [Fact]
    public void Wrapper_Constructors_Should_Reject_A_Null_Specification()
    {
        Should.Throw<ArgumentNullException>(() => new InstrumentedSpecification<Person>(null!)).ParamName.ShouldBe("specification");
        Should.Throw<ArgumentNullException>(() => new CachedSpecification<Person>(null!)).ParamName.ShouldBe("specification");
    }

    [Fact]
    public void Statistics_ToString_Should_Summarise_An_Unused_Specification()
    {
        InstrumentedSpecification<Person> spec = Adult.Instrumented();

        WithInvariantCulture(() => spec.Statistics.ToString())
            .ShouldBe("0 evaluations, 0 satisfied (0.0 %), 0 failed, average 0 ms");
    }

    [Fact]
    public void Statistics_ToString_Should_Report_The_Counters()
    {
        InstrumentedSpecification<Person> spec = Adult.Instrumented();

        spec.IsSatisfiedBy(new Person(20));
        spec.IsSatisfiedBy(new Person(30));
        spec.IsSatisfiedBy(new Person(10));
        spec.IsSatisfiedBy(new Person(40));
        Should.Throw<NullReferenceException>(() => spec.IsSatisfiedBy(null!));

        string text = WithInvariantCulture(() => spec.Statistics.ToString());

        text.ShouldStartWith("4 evaluations, 3 satisfied (75.0 %), 1 failed, average ");
        text.ShouldEndWith(" ms");
    }

    private static string WithInvariantCulture(Func<string> action)
    {
        CultureInfo previous = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;

        try
        {
            return action();
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    [Fact]
    public async Task Memoized_Should_Compute_Once_When_The_Same_Object_Is_Evaluated_Concurrently()
    {
        using ManualResetEventSlim entered = new();
        using ManualResetEventSlim release = new();
        int calls = 0;

        Func<Person, bool> slow = p =>
        {
            Interlocked.Increment(ref calls);
            entered.Set();
            release.Wait(TimeSpan.FromSeconds(10));
            return p.Age >= 18;
        };

        ISpecification<Person> spec = Spec.Where<Person>(p => slow(p)).Memoized();
        Person adult = new(30);

        // The first caller computes while holding the entry's lock; the second waits for that lock
        // and must then reuse the stored result rather than compute again.
        Task<bool> first = Task.Run(() => spec.IsSatisfiedBy(adult), TestContext.Current.CancellationToken);
        entered.Wait(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken).ShouldBeTrue();

        Thread? waiterThread = null;
        Task<bool> second = Task.Factory.StartNew(() =>
        {
            waiterThread = Thread.CurrentThread;
            return spec.IsSatisfiedBy(adult);
        }, TestContext.Current.CancellationToken, TaskCreationOptions.LongRunning, TaskScheduler.Default);

        SpinWait.SpinUntil(() => waiterThread is not null && (waiterThread.ThreadState & ThreadState.WaitSleepJoin) != 0, TimeSpan.FromSeconds(10));
        release.Set();

        (await first).ShouldBeTrue();
        (await second).ShouldBeTrue();
        calls.ShouldBe(1);
    }
}
