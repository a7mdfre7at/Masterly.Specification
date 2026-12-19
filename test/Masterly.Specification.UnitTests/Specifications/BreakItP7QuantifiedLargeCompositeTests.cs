using Shouldly;

namespace Masterly.Specification.UnitTests;

/// <summary>
/// break-it P7 (compile-and-engines): ExpressionPartitioner only cuts below the operators it lists, starting at the
/// body of the outer lambda. ForAny / ForAll / ForNone put the specification inside the lambda of Enumerable.Any /
/// All, which stays whole, so a large AtLeast / Exactly / Xor composite that evaluates on its own overflows the stack
/// once it is applied to a collection: the nested lambda is one generated method with a frame of over 1 MB.
/// Each crash test kills the test host: run them one per process.
/// </summary>
public class BreakItP7QuantifiedLargeCompositeTests
{
    private const int Operands = 100000;

    private sealed class Row
    {
        public int Id { get; set; }
    }

    private sealed class Basket
    {
        public List<Row> Rows { get; set; } = [];
    }

    private static ISpecification<Row> Leaf(int id) => Spec.Where<Row>(r => r.Id == id);

    private static List<ISpecification<Row>> Leaves(int count) => [.. Enumerable.Range(0, count).Select(Leaf)];

    private static ISpecification<Row> XorChain(int operands)
    {
        ISpecification<Row> spec = Leaf(0);
        for (int i = 1; i < operands; i++)
            spec = spec.Xor(Leaf(i));

        return spec;
    }

    private static bool CallOnStack<T>(Func<T, bool> predicate, T value, int stackSize)
    {
        bool result = false;
        Thread thread = new(() => result = predicate(value), stackSize);
        thread.Start();
        thread.Join();
        return result;
    }

    private static Basket BasketOf(int id) => new() { Rows = [new Row { Id = id }] };

    // Crashes the test host.
    [Fact]
    public void IsSatisfiedBy_Of_ForAny_Over_AtLeast_Of_100000_Operands_Should_Not_Overflow_A_1MB_Stack()
    {
        ISpecification<Basket> spec = Specifications.AtLeast(1, Leaves(Operands)).ForAny((Basket b) => b.Rows);

        CallOnStack(spec.IsSatisfiedBy, BasketOf(Operands - 1), 1024 * 1024).ShouldBeTrue();
    }

    // Crashes the test host.
    [Fact]
    public void Compile_Of_ForAll_Over_A_Xor_Chain_Of_100000_Operands_Should_Not_Overflow_A_1MB_Stack()
    {
        Func<Basket, bool> compiled = XorChain(Operands).ForAll((Basket b) => b.Rows).Compile();

        CallOnStack(compiled, BasketOf(Operands - 1), 1024 * 1024).ShouldBeTrue();
    }

    // Crashes the test host.
    [Fact]
    public void IsSatisfiedBy_Of_ForAny_Over_AtLeast_Of_50000_Operands_Should_Not_Overflow_A_512KB_Stack()
    {
        ISpecification<Basket> spec = Specifications.AtLeast(1, Leaves(50000)).ForAny((Basket b) => b.Rows);

        CallOnStack(spec.IsSatisfiedBy, BasketOf(49999), 512 * 1024).ShouldBeTrue();
    }

    // Control: the same composite on its own, compiled in parts, evaluates on a 512 KB stack.
    [Fact]
    public void Control_AtLeast_Of_100000_Operands_On_Its_Own_Evaluates_On_A_512KB_Stack()
    {
        Func<Row, bool> compiled = Specifications.AtLeast(1, Leaves(Operands)).Compile();

        CallOnStack(compiled, new Row { Id = Operands - 1 }, 512 * 1024).ShouldBeTrue();
    }

    // Control: ForAny over a small composite works.
    [Fact]
    public void Control_ForAny_Over_AtLeast_Of_100_Operands_Evaluates()
    {
        ISpecification<Basket> spec = Specifications.AtLeast(1, Leaves(100)).ForAny((Basket b) => b.Rows);

        CallOnStack(spec.IsSatisfiedBy, BasketOf(99), 1024 * 1024).ShouldBeTrue();
        CallOnStack(spec.IsSatisfiedBy, BasketOf(100), 1024 * 1024).ShouldBeFalse();
    }
}
