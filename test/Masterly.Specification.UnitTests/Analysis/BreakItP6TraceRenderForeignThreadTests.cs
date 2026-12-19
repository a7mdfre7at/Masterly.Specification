using Shouldly;

namespace Masterly.Specification.UnitTests;

/// <summary>
/// break-it pass 6, area logic-p5-fixes: pass 5 moved the conditions and the member reads of Trace to the
/// caller's thread, but guarded ToString and ToMermaid of the trace by continuing the whole walk on
/// StackGuard's thread. That walk formats the member values the conditions saw (SpecificationTrace.ValuesText:
/// ToString() of a value, or enumerating a collection), which is code of the caller's. On a deep trace it runs
/// on the other thread while the caller waits in Join, so a value whose ToString takes a lock the caller holds
/// deadlocks. The harness is the one of BreakItP5TraceForeignThreadTests. Nothing here kills the test host:
/// the deadlock is detected with a timeout and leaves a background thread.
/// </summary>
public class BreakItP6TraceRenderForeignThreadTests
{
    // The depth BreakItP5TraceForeignThreadTests uses.
    private const int Operands = 5000;

    private sealed class Holder(Account account, string name)
    {
        // Reads the account consistently, as its getters do.
        public override string ToString()
        {
            lock (account.Gate)
                return name;
        }
    }

    private sealed class Account
    {
        public Account() => Holder = new Holder(this, "Ada");

        public object Gate { get; } = new();

        public Holder Holder { get; }
    }

    private static readonly Holder Nobody = new(new Account(), "nobody");

    // What the fluent builder produces: ((a OR b) AND c) OR d ...
    private static ISpecification<Account> AlternatingChain(int operands)
    {
        ISpecification<Account> leaf = Spec.Where<Account>(a => a.Holder != Nobody);
        ISpecification<Account> spec = leaf;
        for (int i = 1; i < operands; i++)
            spec = i % 2 == 0 ? spec.And(leaf) : spec.Or(leaf);

        return spec;
    }

    // Runs the call on an ordinary thread that holds the account's lock (BreakItP5TraceForeignThreadTests).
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

    // Control: Trace itself, and the readers that format on the caller's thread, complete under that lock.
    [Fact]
    public void Control_Trace_And_GetFailureReasons_Of_A_Deep_Chain_Complete_Under_The_Lock()
    {
        ISpecification<Account> spec = AlternatingChain(Operands);

        CompletesUnderTheAccountLock(account => spec.Trace(account)).ShouldBeTrue();
        CompletesUnderTheAccountLock(account => spec.Trace(account).GetCauses()).ShouldBeTrue();
    }

    // Control: the trace of a shorter chain, which is rendered on the caller's thread, completes under that lock.
    [Fact]
    public void Control_ToString_Of_A_Shorter_Trace_Completes_Under_The_Lock()
    {
        ISpecification<Account> spec = AlternatingChain(200);

        CompletesUnderTheAccountLock(account => spec.Trace(account).ToString().ShouldContain("Holder = Ada")).ShouldBeTrue();
        CompletesUnderTheAccountLock(account => spec.Trace(account).ToMermaid()).ShouldBeTrue();
    }

    // Control: without the lock, the same deep trace is rendered well within the time limit.
    [Fact]
    public void Control_ToString_And_ToMermaid_Of_A_Deep_Trace_Complete_Without_The_Lock()
    {
        ISpecification<Account> spec = AlternatingChain(Operands);
        Account account = new();
        Thread caller = new(() =>
        {
            SpecificationTrace trace = spec.Trace(account);
            trace.ToString().ShouldContain("Holder = Ada");
            trace.ToMermaid().ShouldContain("Holder = Ada");
        })
        {
            IsBackground = true
        };

        caller.Start();
        caller.Join(TimeSpan.FromSeconds(30)).ShouldBeTrue();
    }

    [Fact]
    public void ToString_Of_A_Deep_Trace_Should_Complete_Under_A_Lock_A_Value_Takes()
    {
        ISpecification<Account> spec = AlternatingChain(Operands);

        CompletesUnderTheAccountLock(account => spec.Trace(account).ToString())
            .ShouldBeTrue("ToString of the trace did not return within 30 s while the caller held the lock a traced value's ToString takes");
    }

    [Fact]
    public void ToMermaid_Of_A_Deep_Trace_Should_Complete_Under_A_Lock_A_Value_Takes()
    {
        ISpecification<Account> spec = AlternatingChain(Operands);

        CompletesUnderTheAccountLock(account => spec.Trace(account).ToMermaid())
            .ShouldBeTrue("ToMermaid of the trace did not return within 30 s while the caller held the lock a traced value's ToString takes");
    }
}
