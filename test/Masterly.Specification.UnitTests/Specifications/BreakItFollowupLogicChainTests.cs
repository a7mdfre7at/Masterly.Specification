using Shouldly;

namespace Masterly.Specification.UnitTests;

/// <summary>
/// break-it follow-up FL1 (BI-6.1 remainder): a chain built one operand at a time through Not, Named, Cached or AndNot,
/// or with Implies, Iff, Nand or Nor, recursed once per level in ToExpression, so a long chain overflowed the stack
/// (and killed the test host) where the same chain built with And / Or / Xor evaluates. Run one test at a time.
/// </summary>
public class BreakItFollowupLogicChainTests
{
    // The size of BreakItP6CompositeRecursionTests.
    private const int Operands = 20000;

    // The size BreakItP6CompositeRecursionTests uses on a 512 KB thread.
    private const int Depth = 5000;

    private sealed class Row
    {
        public int Id { get; set; }
    }

    private static readonly Row[] Rows = [new() { Id = 1 }, new() { Id = 7 }, new() { Id = -1 }];

    private static ISpecification<Row> Leaf(int id) => Spec.Where<Row>(r => r.Id == id);

    // Builds the chain one operand at a time, and the outcome it must have for a row by folding the same operators over bools.
    private static (ISpecification<Row> Spec, Func<Row, bool> Expected) Chain(int count,
        Func<ISpecification<Row>, ISpecification<Row>, ISpecification<Row>> link, Func<bool, bool, bool> truth)
    {
        ISpecification<Row> spec = Leaf(0);
        for (int i = 1; i < count; i++)
            spec = link(spec, Leaf(i));

        return (spec, row =>
        {
            bool value = row.Id == 0;
            for (int i = 1; i < count; i++)
                value = truth(value, row.Id == i);

            return value;
        });
    }

    private static (ISpecification<Row>, Func<Row, bool>) NotChain(int count) =>
        Chain(count, static (s, l) => s.Or(l).Not(), static (v, l) => !(v || l));

    private static (ISpecification<Row>, Func<Row, bool>) NamedChain(int count) =>
        Chain(count, static (s, l) => s.Or(l).Named("step"), static (v, l) => v || l);

    private static (ISpecification<Row>, Func<Row, bool>) CachedChain(int count) =>
        Chain(count, static (s, l) => s.Or(l).Cached(), static (v, l) => v || l);

    private static (ISpecification<Row>, Func<Row, bool>) AndNotChain(int count) =>
        Chain(count, static (s, l) => s.AndNot(l), static (v, l) => v && !l);

    private static (ISpecification<Row>, Func<Row, bool>) ImpliesChain(int count) =>
        Chain(count, static (s, l) => s.Implies(l), static (v, l) => !v || l);

    private static (ISpecification<Row>, Func<Row, bool>) IffChain(int count) =>
        Chain(count, static (s, l) => s.Iff(l), static (v, l) => v == l);

    private static (ISpecification<Row>, Func<Row, bool>) NandChain(int count) =>
        Chain(count, static (s, l) => s.Nand(l), static (v, l) => !(v && l));

    private static (ISpecification<Row>, Func<Row, bool>) NorChain(int count) =>
        Chain(count, static (s, l) => s.Nor(l), static (v, l) => !(v || l));

    private static void ShouldEvaluate((ISpecification<Row> Spec, Func<Row, bool> Expected) chain)
    {
        foreach (Row row in Rows)
            chain.Spec.IsSatisfiedBy(row).ShouldBe(chain.Expected(row), $"Id = {row.Id}");
    }

    // A thread with the 512 KB stack that 64-bit IIS gives its threads.
    private static void OnA512KbThread(Action call)
    {
        Exception? failure = null;
        Thread thread = new(() =>
        {
            try
            {
                call();
            }
            catch (Exception exception)
            {
                failure = exception;
            }
        }, 512 * 1024);
        thread.Start();
        thread.Join();
        failure.ShouldBeNull();
    }

    // Control: short chains of every shape evaluate as the bool fold says.
    [Fact]
    public void Control_Short_Chains_Evaluate()
    {
        ShouldEvaluate(NotChain(30));
        ShouldEvaluate(NamedChain(30));
        ShouldEvaluate(CachedChain(30));
        ShouldEvaluate(AndNotChain(30));
        ShouldEvaluate(ImpliesChain(30));
        ShouldEvaluate(IffChain(30));
        ShouldEvaluate(NandChain(30));
        ShouldEvaluate(NorChain(30));
    }

    [Fact]
    public void IsSatisfiedBy_Of_A_Long_Chain_Through_Not_Should_Not_Overflow_The_Stack() => ShouldEvaluate(NotChain(Operands));

    [Fact]
    public void IsSatisfiedBy_Of_A_Long_Chain_Through_Named_Should_Not_Overflow_The_Stack() => ShouldEvaluate(NamedChain(Operands));

    // Control: Cached() snapshots the expression when it is created, so a chain through it is never built recursively.
    [Fact]
    public void Control_A_Long_Chain_Through_Cached_Evaluates() => ShouldEvaluate(CachedChain(Operands));

    [Fact]
    public void IsSatisfiedBy_Of_A_Long_AndNot_Chain_Should_Not_Overflow_The_Stack() => ShouldEvaluate(AndNotChain(Operands));

    [Fact]
    public void IsSatisfiedBy_Of_A_Long_Implies_Chain_Should_Not_Overflow_The_Stack() => ShouldEvaluate(ImpliesChain(Operands));

    [Fact]
    public void IsSatisfiedBy_Of_A_Long_Iff_Chain_Should_Not_Overflow_The_Stack() => ShouldEvaluate(IffChain(Operands));

    [Fact]
    public void IsSatisfiedBy_Of_A_Long_Nand_Chain_Should_Not_Overflow_The_Stack() => ShouldEvaluate(NandChain(Operands));

    [Fact]
    public void IsSatisfiedBy_Of_A_Long_Nor_Chain_Should_Not_Overflow_The_Stack() => ShouldEvaluate(NorChain(Operands));

    [Fact]
    public void IsSatisfiedBy_Of_Chains_Through_Not_And_Named_On_A_512KB_Thread_Should_Not_Overflow_The_Stack()
    {
        (ISpecification<Row>, Func<Row, bool>) not = NotChain(Depth);
        (ISpecification<Row>, Func<Row, bool>) named = NamedChain(Depth);

        OnA512KbThread(() =>
        {
            ShouldEvaluate(not);
            ShouldEvaluate(named);
        });
    }

    [Fact]
    public void IsSatisfiedBy_Of_Binary_Chains_On_A_512KB_Thread_Should_Not_Overflow_The_Stack()
    {
        (ISpecification<Row>, Func<Row, bool>)[] chains =
            [AndNotChain(Depth), ImpliesChain(Depth), IffChain(Depth), NandChain(Depth), NorChain(Depth)];

        OnA512KbThread(() =>
        {
            foreach ((ISpecification<Row>, Func<Row, bool>) chain in chains)
                ShouldEvaluate(chain);
        });
    }

    [Fact]
    public void Evaluate_And_Simplify_Of_A_Long_Chain_Through_Not_Should_Not_Overflow_The_Stack()
    {
        (ISpecification<Row> spec, Func<Row, bool> expected) = NotChain(Operands);

        spec.Evaluate(Rows[0]).IsSatisfied.ShouldBe(expected(Rows[0]));
        spec.Simplify().IsSatisfiedBy(Rows[0]).ShouldBe(expected(Rows[0]));
    }

    // Control: the tree-based features read the object graph, with their own stack guard.
    [Fact]
    public void Control_A_Long_Implies_Chain_Is_Traced_And_Described_On_A_512KB_Thread()
    {
        (ISpecification<Row> spec, Func<Row, bool> expected) = ImpliesChain(Depth);

        OnA512KbThread(() =>
        {
            spec.Trace(Rows[0]).IsSatisfied.ShouldBe(expected(Rows[0]));
            spec.Describe().ShouldContain("IMPLIES");
        });
    }
}
