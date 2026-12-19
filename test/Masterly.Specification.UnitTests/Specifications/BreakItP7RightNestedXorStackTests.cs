using Shouldly;

namespace Masterly.Specification.UnitTests;

/// <summary>
/// break-it P7 (compile-and-engines): a Xor (or Iff) chain nested on the right, a.Xor(b.Xor(c.Xor(...))), compiles
/// to a method whose frame grows with the square of the nesting depth: every level leaves a value on the IL stack
/// across the branches of the next <c>cond ? 1 : 0</c>, and the JIT spills each of them at every join. With 400
/// operands (under ExpressionPartitioner.Threshold, so compiled whole) the frame is larger than a 1 MB stack and the
/// first call kills the process. Above the threshold the parts of 1,000 nodes still have frames of about 30 KB each
/// and nest, so 3,000 operands overflow 1 MB again. Each crash test kills the test host: run them one per process.
/// </summary>
public class BreakItP7RightNestedXorStackTests
{
    private sealed class Row
    {
        public int Id { get; set; }
    }

    private static ISpecification<Row> Leaf(int id) => Spec.Where<Row>(r => r.Id == id);

    // a0.Xor(a1.Xor(a2.Xor(...))): true when exactly one operand holds, as it does for every Id in range.
    private static ISpecification<Row> RightNestedXor(int operands)
    {
        ISpecification<Row> spec = Leaf(operands - 1);
        for (int i = operands - 2; i >= 0; i--)
            spec = Leaf(i).Xor(spec);

        return spec;
    }

    private static ISpecification<Row> RightNestedIff(int operands)
    {
        ISpecification<Row> spec = Leaf(operands - 1);
        for (int i = operands - 2; i >= 0; i--)
            spec = Leaf(i).Iff(spec);

        return spec;
    }

    private static ISpecification<Row> LeftNestedXor(int operands)
    {
        ISpecification<Row> spec = Leaf(0);
        for (int i = 1; i < operands; i++)
            spec = spec.Xor(Leaf(i));

        return spec;
    }

    private static (bool InRange, bool OutOfRange) CallOnStack(Func<Row, bool> predicate, int operands, int stackSize)
    {
        (bool, bool) result = default;
        Thread thread = new(() => result = (predicate(new Row { Id = operands - 1 }), predicate(new Row { Id = -1 })), stackSize);
        thread.Start();
        thread.Join();
        return result;
    }

    // Crashes the test host: "Stack overflow" in the generated method.
    [Fact]
    public void IsSatisfiedBy_Of_A_Right_Nested_Xor_Chain_Of_400_Operands_Should_Not_Overflow_A_1MB_Stack()
    {
        ISpecification<Row> spec = RightNestedXor(400);

        CallOnStack(spec.IsSatisfiedBy, 400, 1024 * 1024).ShouldBe((true, false));
    }

    // Crashes the test host.
    [Fact]
    public void Compile_Of_A_Right_Nested_Xor_Chain_Of_500_Operands_Should_Not_Overflow_A_1MB_Stack()
    {
        CallOnStack(RightNestedXor(500).Compile(), 500, 1024 * 1024).ShouldBe((true, false));
    }

    // Crashes the test host.
    [Fact]
    public void Cached_Of_A_Right_Nested_Xor_Chain_Of_300_Operands_Should_Not_Overflow_A_256KB_Stack()
    {
        CallOnStack(RightNestedXor(300).Cached().IsSatisfiedBy, 300, 256 * 1024).ShouldBe((true, false));
    }

    // Crashes the test host: above the threshold the expression is compiled in parts, whose frames nest.
    [Fact]
    public void Compile_Of_A_Right_Nested_Xor_Chain_Of_3000_Operands_Should_Not_Overflow_A_1MB_Stack()
    {
        CallOnStack(RightNestedXor(3000).Compile(), 3000, 1024 * 1024).ShouldBe((true, false));
    }

    // Crashes the test host.
    [Fact]
    public void Compile_Of_A_Right_Nested_Iff_Chain_Of_500_Operands_Should_Not_Overflow_A_1MB_Stack()
    {
        Func<Row, bool> compiled = RightNestedIff(500).Compile();
        Thread thread = new(() => compiled(new Row { Id = 499 }), 1024 * 1024);
        thread.Start();
        thread.Join();
    }

    // Control: the same operands nested on the left evaluate on a 256 KB stack.
    [Fact]
    public void Control_A_Left_Nested_Xor_Chain_Of_500_Operands_Evaluates_On_A_256KB_Stack()
    {
        CallOnStack(LeftNestedXor(500).Compile(), 500, 256 * 1024).ShouldBe((true, false));
    }

    // Control: a short right-nested chain gives the right answers.
    [Fact]
    public void Control_A_Right_Nested_Xor_Chain_Of_100_Operands_Evaluates()
    {
        CallOnStack(RightNestedXor(100).Compile(), 100, 1024 * 1024).ShouldBe((true, false));
    }
}
