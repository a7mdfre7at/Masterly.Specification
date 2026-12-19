using System.Diagnostics;
using System.Linq.Expressions;
using Shouldly;

namespace Masterly.Specification.UnitTests;

/// <summary>
/// break-it pass 3, area logic-p2-fixes. Each test states the expected behaviour; a failing test is a defect.
/// </summary>
public class BreakItP3LogicP2FixesTests
{
    private static readonly int Depth = int.Parse(Environment.GetEnvironmentVariable("BI_P3_DEPTH") ?? "5000");

    private sealed class Row
    {
        public int Id { get; set; }
        public DateTimeOffset At { get; set; }
    }

    // ---------------------------------------------------------------- conditions run on a foreign thread

    private sealed class Account
    {
        private readonly object _gate = new();
        private readonly int _balance;

        public Account(int balance) => _balance = balance;

        public object Gate => _gate;

        public List<int> ReaderThreads { get; } = [];

        public bool TimedOut { get; private set; }

        // A thread-safe entity: every read takes the lock of the entity, which is reentrant for its owner.
        public int Balance
        {
            get
            {
                if (!Monitor.TryEnter(_gate, TimeSpan.FromSeconds(5)))
                {
                    TimedOut = true;
                    throw new TimeoutException("Balance was read on thread " + Environment.CurrentManagedThreadId + " while another thread holds the lock.");
                }

                try
                {
                    ReaderThreads.Add(Environment.CurrentManagedThreadId);
                    return _balance;
                }
                finally
                {
                    Monitor.Exit(_gate);
                }
            }
        }
    }

    private sealed class BalanceIsOneOf(int count) : Specification<Account>
    {
        public override Expression<Func<Account, bool>> ToExpression()
        {
            ParameterExpression account = Expression.Parameter(typeof(Account), "a");
            Expression balance = Expression.Property(account, nameof(Account.Balance));
            Expression body = Expression.Equal(balance, Expression.Constant(0));
            for (int i = 1; i < count; i++)
                body = Expression.OrElse(body, Expression.Equal(balance, Expression.Constant(i)));

            return Expression.Lambda<Func<Account, bool>>(body, account);
        }
    }

    private static T OnDedicatedThread<T>(Func<T> action)
    {
        T result = default!;
        Exception? failure = null;
        Thread thread = new(() =>
        {
            try
            {
                result = action();
            }
            catch (Exception exception)
            {
                failure = exception;
            }
        });
        thread.Start();
        thread.Join();

        if (failure is not null)
            throw new InvalidOperationException("The call failed: " + failure.Message, failure);

        return result;
    }

    // Control: a short chain is evaluated where it is called, lock held or not.
    [Fact]
    public void Control_Evaluate_Under_The_Entity_Lock_Works_For_A_Short_Chain()
    {
        Account account = new(7);
        EvaluationResult result = OnDedicatedThread(() =>
        {
            lock (account.Gate)
                return new BalanceIsOneOf(50).Evaluate(account);
        });

        result.IsSatisfied.ShouldBeTrue();
    }

    // Control: the compiled path of the same long chain reads the entity on the calling thread.
    [Fact]
    public void Control_IsSatisfiedBy_Under_The_Entity_Lock_Works_For_A_Long_Chain()
    {
        Account account = new(Depth - 1);
        BalanceIsOneOf spec = new(Depth);
        bool result = OnDedicatedThread(() =>
        {
            lock (account.Gate)
                return spec.IsSatisfiedBy(account) && spec.IsSatisfiedBy(account);
        });

        result.ShouldBeTrue();
        account.TimedOut.ShouldBeFalse();
    }

    [Fact]
    public void Evaluate_Should_Read_The_Object_On_The_Calling_Thread()
    {
        Account account = new(Depth - 1);
        int caller = 0;
        OnDedicatedThread(() =>
        {
            caller = Environment.CurrentManagedThreadId;
            return new BalanceIsOneOf(Depth).Evaluate(account);
        });

        account.ReaderThreads.Distinct().ShouldBe([caller]);
    }

    [Fact]
    public void Evaluate_Under_The_Entity_Lock_Should_Not_Block_For_A_Long_Chain()
    {
        Account account = new(Depth - 1);
        Stopwatch watch = Stopwatch.StartNew();
        EvaluationResult result = OnDedicatedThread(() =>
        {
            lock (account.Gate)
                return new BalanceIsOneOf(Depth).Evaluate(account);
        });

        account.TimedOut.ShouldBeFalse("waited " + watch.Elapsed);
        result.IsSatisfied.ShouldBeTrue();
    }

    // ---------------------------------------------------------------- the pool is the only fresh stack

    private static ISpecification<Row> AnyOf(int count) =>
        Specifications.AnyOf(Enumerable.Range(0, count).Select(id => Spec.Where<Row>(r => r.Id == id)).ToList());

    [Fact]
    public void IsSatisfiedBy_Should_Complete_When_Every_Pool_Thread_Evaluates_A_Long_Chain()
    {
        ISpecification<Row> spec = AnyOf(Depth);
        spec.IsSatisfiedBy(new Row { Id = 1 }).ShouldBeTrue();

        ThreadPool.GetMinThreads(out int minWorkers, out int minIo);
        ThreadPool.GetMaxThreads(out int maxWorkers, out int maxIo);
        int workers = Environment.ProcessorCount;
        ThreadPool.SetMinThreads(workers, minIo).ShouldBeTrue();
        ThreadPool.SetMaxThreads(workers, maxIo).ShouldBeTrue();

        // This test occupies one pool thread itself, so the other workers of the capped pool make the calls.
        using CountdownEvent ready = new(workers - 1);
        using ManualResetEventSlim go = new();
        int finished = 0;
        Task[] tasks = [];
        bool completed;

        try
        {
            tasks = Enumerable.Range(0, workers - 1).Select(_ => Task.Run(() =>
            {
                ready.Signal();
                go.Wait();
                spec.IsSatisfiedBy(new Row { Id = 2 });
                Interlocked.Increment(ref finished);
            })).ToArray();

            ready.Wait(TimeSpan.FromSeconds(30)).ShouldBeTrue("the workers did not all start");
            go.Set();

            completed = Task.WaitAll(tasks, TimeSpan.FromSeconds(15));
        }
        finally
        {
            ThreadPool.SetMaxThreads(maxWorkers, maxIo);
            ThreadPool.SetMinThreads(minWorkers, minIo);
        }

        int finishedInTime = Volatile.Read(ref finished);
        Task.WaitAll(tasks, TimeSpan.FromSeconds(120));

        completed.ShouldBeTrue("only " + finishedInTime + " of " + (workers - 1) + " calls returned within 15 s on a pool capped at " + workers + " threads");
    }

    // ---------------------------------------------------------------- strict comparison and delegate reuse

    // A specification that builds its expression from its current state, with the value as a constant.
    private sealed class HasOffset : Specification<Row>
    {
        public DateTimeOffset Wanted { get; set; }

        public override Expression<Func<Row, bool>> ToExpression()
        {
            ParameterExpression row = Expression.Parameter(typeof(Row), "r");
            Expression body = Expression.Call(
                Expression.Property(row, nameof(Row.At)),
                typeof(DateTimeOffset).GetMethod(nameof(DateTimeOffset.EqualsExact))!,
                Expression.Constant(Wanted));

            return Expression.Lambda<Func<Row, bool>>(body, row);
        }
    }

    private static readonly DateTimeOffset NoonUtc = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset SameInstantInAmman = NoonUtc.ToOffset(TimeSpan.FromHours(3));

    [Fact]
    public void IsSatisfiedBy_Should_Follow_A_Constant_That_Changed_Its_Offset()
    {
        Row row = new() { At = SameInstantInAmman };
        HasOffset spec = new() { Wanted = NoonUtc };

        spec.IsSatisfiedBy(row).ShouldBeFalse();

        spec.Wanted = SameInstantInAmman;

        spec.ToExpression().Compile()(row).ShouldBeTrue();
        spec.IsSatisfiedBy(row).ShouldBeTrue();
    }

    [Fact]
    public void Trace_Should_Agree_With_IsSatisfiedBy_For_A_Cached_Specification_Whose_Constant_Changed_Its_Offset()
    {
        Row row = new() { At = SameInstantInAmman };
        HasOffset inner = new() { Wanted = NoonUtc };
        ISpecification<Row> cached = inner.Cached();

        inner.Wanted = SameInstantInAmman;

        cached.IsSatisfiedBy(row).ShouldBeFalse();
        cached.Trace(row).IsSatisfied.ShouldBe(cached.IsSatisfiedBy(row));
    }

    // ---------------------------------------------------------------- a captured array that is null

    private sealed class IdIsNotIn(int[]? ids) : Specification<Row>
    {
        public override Expression<Func<Row, bool>> ToExpression() => r => !ids!.Contains(r.Id);
    }

    // What the lambda means as written: a null array is an empty span, so nothing is in it.
    [Fact]
    public void Control_A_Null_Captured_Array_Contains_Nothing_In_The_Lambda_As_Written()
    {
        int[]? ids = null;
        Expression<Func<Row, bool>> lambda = r => ids!.Contains(r.Id);

        lambda.Compile()(new Row { Id = 1 }).ShouldBeFalse();
        new IdIsNotIn(null).IsSatisfiedBy(new Row { Id = 1 }).ShouldBeTrue();
    }
}
