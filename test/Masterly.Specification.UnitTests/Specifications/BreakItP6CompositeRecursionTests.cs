using Shouldly;

namespace Masterly.Specification.UnitTests;

/// <summary>
/// break-it pass 6, area logic-p5-fixes: the pass-5 first-evaluation tests build their chain with
/// Specifications.AnyOf, which folds the operands in a loop. A chain built the usual way, one operand at a time
/// with .Or() / .And() / .Xor() (or the | &amp; ^ operators, or the fluent builder), is a left-nested object
/// graph, and every composite's ToExpression() calls Left.ToExpression() with no stack guard. IsSatisfiedBy
/// calls ToExpression() on the caller's thread before anything moves to StackGuard's thread, on every call.
/// The overflow kills the test host. Run one test at a time.
/// </summary>
public class BreakItP6CompositeRecursionTests
{
    // The size of BreakItP5FirstEvaluationStackTests.
    private const int Operands = 20000;

    // The depth the pass-3, pass-4 and pass-5 tests use.
    private const int Depth = 5000;

    private sealed class Row
    {
        public int Id { get; set; }
    }

    private static readonly Row One = new() { Id = 1 };

    private static ISpecification<Row> Leaf(int id) => Spec.Where<Row>(r => r.Id == id);

    // spec = spec.Or(next), as a loop over a list of ids writes it.
    private static ISpecification<Row> OrChain(int count)
    {
        ISpecification<Row> spec = Leaf(0);
        for (int i = 1; i < count; i++)
            spec = spec.Or(Leaf(i));

        return spec;
    }

    private static ISpecification<Row> XorChain(int count)
    {
        ISpecification<Row> spec = Leaf(0);
        for (int i = 1; i < count; i++)
            spec = spec.Xor(Leaf(i));

        return spec;
    }

    // A thread with the 512 KB stack that 64-bit IIS gives its threads, as BreakItP5FirstEvaluationStackTests uses.
    private static bool OnA512KbThread(Func<bool> call)
    {
        bool result = false;
        Thread thread = new(() => result = call(), 512 * 1024);
        thread.Start();
        thread.Join();
        return result;
    }

    // Control: the same operands folded by Specifications.AnyOf evaluate (what pass 5 fixed).
    [Fact]
    public void Control_AnyOf_Of_The_Same_Operands_Evaluates()
    {
        Specifications.AnyOf(Enumerable.Range(0, Operands).Select(Leaf).ToList()).IsSatisfiedBy(One).ShouldBeTrue();
    }

    // Control: the tree-based features handle the fluent chain, as the README says ("chains of any length built with And / Or").
    [Fact]
    public void Control_The_Fluent_Chain_Is_Traced_And_Described()
    {
        ISpecification<Row> spec = OrChain(Operands);

        spec.Trace(One).IsSatisfied.ShouldBeTrue();
        spec.Describe().ShouldContain(" OR ");
    }

    [Fact]
    public void IsSatisfiedBy_Of_A_Fluent_Or_Chain_Should_Not_Overflow_The_Stack()
    {
        OrChain(Operands).IsSatisfiedBy(One).ShouldBeTrue();
    }

    [Fact]
    public void IsSatisfiedBy_Of_A_Fluent_Or_Chain_On_A_512KB_Thread_Should_Not_Overflow_The_Stack()
    {
        ISpecification<Row> spec = OrChain(Depth);

        OnA512KbThread(() => spec.IsSatisfiedBy(One)).ShouldBeTrue();
    }

    // Control: a Xor chain of the size the pass-5 Xor test uses evaluates.
    [Fact]
    public void Control_A_Xor_Chain_Of_30_Evaluates()
    {
        // Exactly one operand (Id == 1) holds.
        XorChain(30).IsSatisfiedBy(One).ShouldBeTrue();
    }

    [Fact]
    public void IsSatisfiedBy_Of_A_Xor_Chain_Should_Not_Overflow_The_Stack()
    {
        XorChain(Depth).IsSatisfiedBy(One).ShouldBeTrue();
    }

    [Fact]
    public void IsSatisfiedBy_Of_A_Xor_Chain_On_A_512KB_Thread_Should_Not_Overflow_The_Stack()
    {
        ISpecification<Row> spec = XorChain(1500);

        OnA512KbThread(() => spec.IsSatisfiedBy(One)).ShouldBeTrue();
    }
}
