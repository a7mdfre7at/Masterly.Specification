using Shouldly;

namespace Masterly.Specification.UnitTests;

/// <summary>
/// break-it pass 7, area expression-building: a Xor or Iff chain nested on the right, a.Xor(b.Xor(c.Xor(...))).
/// Past a few operands Xor / Iff compare their operands as numbers, (A ? 1 : 0) != (B ? 1 : 0); nested on the
/// right, each level leaves a value on the evaluation stack while the rest is evaluated, and the compiled
/// delegate's frame grows with the square of the depth. The first IsSatisfiedBy overflows the stack.
/// A stack overflow kills the test host: run each test in its own process.
/// </summary>
public class BreakItP7RightNestedXorThreadStackTests
{
    private sealed class Row
    {
        public int Id { get; set; }
    }

    private static ISpecification<Row> Leaf(int k) => Spec.Where<Row>(r => r.Id != k);

    // The row has Id 1: Leaf(1) is false, any other leaf is true.
    private static ISpecification<Row> RightNestedXor(int operands)
    {
        ISpecification<Row> spec = Leaf(-1);
        for (int i = 0; i < operands; i++)
            spec = Leaf(1).Xor(spec);

        return spec;
    }

    private static ISpecification<Row> LeftNestedXor(int operands)
    {
        ISpecification<Row> spec = Leaf(-1);
        for (int i = 0; i < operands; i++)
            spec = spec.Xor(Leaf(1));

        return spec;
    }

    private static ISpecification<Row> RightNestedIff(int operands)
    {
        ISpecification<Row> spec = Leaf(-1);
        for (int i = 0; i < operands; i++)
            spec = Leaf(-i - 2).Iff(spec);

        return spec;
    }

    private static void OnAThreadOf(int stackSize, Action action)
    {
        Exception? failure = null;
        Thread thread = new(() =>
        {
            try { action(); }
            catch (Exception exception) { failure = exception; }
        }, stackSize);
        thread.Start();
        thread.Join();
        if (failure is not null)
            throw new Exception(failure.ToString());
    }

    [Fact]
    public void Control_A_Left_Nested_Xor_Chain_Of_3000_Operands_Evaluates_On_A_512KB_Thread()
    {
        OnAThreadOf(512 * 1024, () => LeftNestedXor(3000).IsSatisfiedBy(new Row { Id = 1 }).ShouldBeTrue());
    }

    [Fact]
    public void Control_A_Right_Nested_Xor_Chain_Of_200_Operands_Evaluates_On_A_512KB_Thread()
    {
        OnAThreadOf(512 * 1024, () => RightNestedXor(200).IsSatisfiedBy(new Row { Id = 1 }).ShouldBeTrue());
    }

    [Fact]
    public void Control_A_Right_Nested_Xor_Chain_Of_300_Operands_Builds_Its_Expression_On_A_512KB_Thread()
    {
        OnAThreadOf(512 * 1024, () => RightNestedXor(300).ToExpression().ShouldNotBeNull());
    }

    [Fact]
    public void IsSatisfiedBy_Of_A_Right_Nested_Xor_Chain_Of_300_Operands_On_A_512KB_Thread_Should_Not_Overflow_The_Stack()
    {
        OnAThreadOf(512 * 1024, () => RightNestedXor(300).IsSatisfiedBy(new Row { Id = 1 }).ShouldBeTrue());
    }

    [Fact]
    public void IsSatisfiedBy_Of_A_Right_Nested_Iff_Chain_Of_300_Operands_On_A_512KB_Thread_Should_Not_Overflow_The_Stack()
    {
        OnAThreadOf(512 * 1024, () => RightNestedIff(300).IsSatisfiedBy(new Row { Id = 1 }).ShouldBeTrue());
    }

    [Fact]
    public void IsSatisfiedBy_Of_A_Right_Nested_Xor_Chain_Of_500_Operands_On_A_1MB_Thread_Should_Not_Overflow_The_Stack()
    {
        OnAThreadOf(1024 * 1024, () => RightNestedXor(500).IsSatisfiedBy(new Row { Id = 1 }).ShouldBeTrue());
    }

    // A thread of the default size (maxStackSize 0).
    [Fact]
    public void IsSatisfiedBy_Of_A_Right_Nested_Xor_Chain_Of_600_Operands_On_A_Default_Thread_Should_Not_Overflow_The_Stack()
    {
        OnAThreadOf(0, () => RightNestedXor(600).IsSatisfiedBy(new Row { Id = 1 }).ShouldBeTrue());
    }

    // Past 10,000 nodes the expression is compiled in parts; each part still has a frame of tens of kilobytes.
    [Fact]
    public void IsSatisfiedBy_Of_A_Right_Nested_Xor_Chain_Of_6000_Operands_On_A_Default_Thread_Should_Not_Overflow_The_Stack()
    {
        OnAThreadOf(0, () => RightNestedXor(6000).IsSatisfiedBy(new Row { Id = 1 }).ShouldBeTrue());
    }

    [Fact]
    public void Compile_Of_A_Right_Nested_Xor_Chain_Of_600_Operands_On_A_Default_Thread_Should_Not_Overflow_The_Stack()
    {
        OnAThreadOf(0, () => RightNestedXor(600).Compile()(new Row { Id = 1 }).ShouldBeTrue());
    }
}
