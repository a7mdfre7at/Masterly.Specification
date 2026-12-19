using Shouldly;

namespace Masterly.Specification.UnitTests;

/// <summary>
/// break-it pass 5, area logic-p4-fixes: when a deep tree runs the stack low, Trace continues on StackGuard's
/// dedicated thread, and from there on it runs the conditions (and reads the entity's members) on that other
/// thread while the caller waits in Join. A getter that takes a lock the caller holds then deadlocks, and a
/// condition that reads thread-static state sees another thread's value, so Trace disagrees with IsSatisfiedBy.
/// Nothing here kills the test host: the deadlock is detected with a timeout and leaves a background thread.
/// </summary>
public class BreakItP5TraceForeignThreadTests
{
    // The depth the pass-3 and pass-4 pool tests use (BreakItP4PoolCompileTests.Depth).
    private const int Operands = 5000;

    // ---------------------------------------------------------------- 1. a lock the entity's getters also take

    private sealed class Account
    {
        private readonly object _gate = new();
        private readonly int _balance = 1;

        public object Gate => _gate;

        public int Balance
        {
            get
            {
                lock (_gate)
                    return _balance;
            }
        }
    }

    private static ISpecification<Account> BalanceLeaf(int i)
    {
        int floor = -i - 1;
        return Spec.Where<Account>(a => a.Balance != floor);
    }

    // What the fluent builder produces: ((a OR b) AND c) OR d ...
    private static ISpecification<Account> AlternatingChain(int operands)
    {
        ISpecification<Account> spec = BalanceLeaf(0);
        for (int i = 1; i < operands; i++)
            spec = i % 2 == 0 ? spec.And(BalanceLeaf(i)) : spec.Or(BalanceLeaf(i));

        return spec;
    }

    // Runs the call on an ordinary thread that holds the account's lock, as a caller that
    // checks and then updates the account atomically would.
    private static bool CompletesUnderTheAccountLock(Action<Account> call)
    {
        Account account = new();
        Thread caller = new(() =>
        {
            lock (account.Gate)
                call(account);
        })
        {
            IsBackground = true
        };

        caller.Start();
        return caller.Join(TimeSpan.FromSeconds(30));
    }

    // Control: IsSatisfiedBy and Evaluate of the same chain are safe under that lock, as the README says.
    [Fact]
    public void Control_IsSatisfiedBy_And_Evaluate_Complete_Under_A_Lock_The_Getters_Take()
    {
        ISpecification<Account> spec = AlternatingChain(Operands);

        CompletesUnderTheAccountLock(account => spec.IsSatisfiedBy(account)).ShouldBeTrue();
        CompletesUnderTheAccountLock(account => spec.Evaluate(account)).ShouldBeTrue();
    }

    // Control: Trace of a shorter chain, which stays on the caller's thread, is safe under that lock too.
    [Fact]
    public void Control_Trace_Of_A_Shorter_Chain_Completes_Under_A_Lock_The_Getters_Take()
    {
        ISpecification<Account> spec = AlternatingChain(500);

        CompletesUnderTheAccountLock(account => spec.Trace(account)).ShouldBeTrue();
    }

    [Fact]
    public void Trace_Of_A_Deep_Chain_Should_Complete_Under_A_Lock_The_Getters_Take()
    {
        ISpecification<Account> spec = AlternatingChain(Operands);

        CompletesUnderTheAccountLock(account => spec.Trace(account))
            .ShouldBeTrue("Trace did not return within 30 s while the caller held the lock the entity's getter takes");
    }

    // ---------------------------------------------------------------- 2. thread-static state

    private static class Ambient
    {
        [ThreadStatic]
        private static int t_tenant;

        private static readonly AsyncLocal<int> FlowingTenant = new();

        // An ambient value kept per thread, as a tenant or user context often is.
        public static int Tenant
        {
            get => t_tenant;
            set => t_tenant = value;
        }

        public static int AsyncLocalTenant
        {
            get => FlowingTenant.Value;
            set => FlowingTenant.Value = value;
        }
    }

    private sealed class Document
    {
        public int Tenant { get; set; }
    }

    // ((own OR false) AND true) OR false ...: the outcome is the outcome of the first, deepest condition.
    private static ISpecification<Document> ChainDecidedByItsDeepestCondition(ISpecification<Document> own, int operands)
    {
        ISpecification<Document> spec = own;
        for (int i = 1; i < operands; i++)
        {
            int other = -i;
            spec = i % 2 == 0
                ? spec.And(Spec.Where<Document>(d => d.Tenant != other))
                : spec.Or(Spec.Where<Document>(d => d.Tenant == other));
        }

        return spec;
    }

    private static (bool Satisfied, bool Traced) EvaluateAndTrace(ISpecification<Document> own, int operands)
    {
        (bool, bool) outcome = default;
        Thread caller = new(() =>
        {
            Ambient.Tenant = 7;
            Ambient.AsyncLocalTenant = 7;
            Document document = new() { Tenant = 7 };
            ISpecification<Document> spec = ChainDecidedByItsDeepestCondition(own, operands);
            outcome = (spec.IsSatisfiedBy(document), spec.Trace(document).IsSatisfied);
        });

        caller.Start();
        caller.Join();
        return outcome;
    }

    // Control: on a shorter chain, Trace reads the caller's thread-static value and agrees with IsSatisfiedBy.
    [Fact]
    public void Control_Trace_Of_A_Shorter_Chain_Sees_The_Callers_Thread_Static_State()
    {
        EvaluateAndTrace(Spec.Where<Document>(d => d.Tenant == Ambient.Tenant), 500).ShouldBe((true, true));
    }

    // Control: an AsyncLocal flows to the dedicated thread, so that deep chain is traced correctly.
    [Fact]
    public void Control_Trace_Of_A_Deep_Chain_Sees_The_Callers_AsyncLocal_State()
    {
        EvaluateAndTrace(Spec.Where<Document>(d => d.Tenant == Ambient.AsyncLocalTenant), Operands).ShouldBe((true, true));
    }

    [Fact]
    public void Trace_Of_A_Deep_Chain_Should_Agree_With_IsSatisfiedBy_When_A_Condition_Reads_Thread_Static_State()
    {
        (bool satisfied, bool traced) = EvaluateAndTrace(Spec.Where<Document>(d => d.Tenant == Ambient.Tenant), Operands);

        satisfied.ShouldBeTrue();
        traced.ShouldBe(satisfied, "Trace evaluated the deepest condition on another thread, where the thread-static value is 0");
    }
}
