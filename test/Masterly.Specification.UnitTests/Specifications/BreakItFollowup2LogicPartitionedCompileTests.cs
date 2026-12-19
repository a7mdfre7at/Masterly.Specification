using Shouldly;

namespace Masterly.Specification.UnitTests;

/// <summary>
/// break-it follow-up FL8, Xor remainder: a Xor chain of 100,000 operands compiled, but its delegate overflowed the
/// stack when it was called. The whole expression was one generated method whose frame grows with the number of
/// <c>cond ? 1 : 0</c> nodes in it (over 1 MB here), and the sums of Exactly, AtLeast, AtMost and a scorecard's
/// threshold did the same. Each delegate is called on a thread with a small stack.
/// </summary>
public class BreakItFollowup2LogicPartitionedCompileTests
{
    private const int Operands = 100000;

    private sealed class Row
    {
        public int Id { get; set; }
    }

    private static ISpecification<Row> Leaf(int id) => Spec.Where<Row>(r => r.Id == id);

    private static List<ISpecification<Row>> Leaves(int count) => [.. Enumerable.Range(0, count).Select(Leaf)];

    // True when exactly one operand holds, as it does for every Id in range.
    private static ISpecification<Row> XorChain(int operands)
    {
        ISpecification<Row> spec = Leaf(0);
        for (int i = 1; i < operands; i++)
            spec = spec.Xor(Leaf(i));

        return spec;
    }

    private static (bool InRange, bool OutOfRange) CallOnStack(Func<Row, bool> predicate, int stackSize)
    {
        (bool, bool) result = default;
        Thread thread = new(() => result = (predicate(new Row { Id = Operands - 1 }), predicate(new Row { Id = -1 })), stackSize);
        thread.Start();
        thread.Join();
        return result;
    }

    // The constants of the compiled lambda's closure (System.Runtime.CompilerServices.Closure, which the reference
    // assemblies of .NET 8 and 10 do not expose) include the parts' delegates.
    private static bool EmbedsDelegates(Delegate compiled) =>
        compiled.Target?.GetType().GetField("Constants")?.GetValue(compiled.Target) is object[] constants
            && constants.Any(static c => c is Delegate);

    [Theory]
    [InlineData(1024 * 1024)]
    [InlineData(512 * 1024)]
    public void IsSatisfiedBy_Of_A_Xor_Chain_Of_100000_Operands_Should_Not_Overflow_The_Stack(int stackSize)
    {
        ISpecification<Row> spec = XorChain(Operands);

        CallOnStack(spec.IsSatisfiedBy, stackSize).ShouldBe((true, false));
    }

    [Theory]
    [InlineData(1024 * 1024)]
    [InlineData(512 * 1024)]
    public void Compile_Of_A_Xor_Chain_Of_100000_Operands_Should_Not_Overflow_The_Stack(int stackSize)
    {
        CallOnStack(XorChain(Operands).Compile(), stackSize).ShouldBe((true, false));
    }

    [Fact]
    public void Cached_Of_A_Xor_Chain_Of_100000_Operands_Should_Not_Overflow_The_Stack()
    {
        CallOnStack(XorChain(Operands).Cached().IsSatisfiedBy, 1024 * 1024).ShouldBe((true, false));
    }

    [Fact]
    public void Compile_Of_Exactly_Over_100000_Operands_Should_Not_Overflow_The_Stack()
    {
        CallOnStack(Specifications.Exactly(1, Leaves(Operands)).Compile(), 1024 * 1024).ShouldBe((true, false));
    }

    [Fact]
    public void Compile_Of_AtLeast_Over_100000_Operands_Should_Not_Overflow_The_Stack()
    {
        CallOnStack(Specifications.AtLeast(1, Leaves(Operands)).Compile(), 1024 * 1024).ShouldBe((true, false));
    }

    [Fact]
    public void Compile_Of_AtMost_Over_100000_Operands_Should_Not_Overflow_The_Stack()
    {
        CallOnStack(Specifications.AtMost(0, Leaves(Operands)).Compile(), 1024 * 1024).ShouldBe((false, true));
    }

    [Fact]
    public void Compile_Of_A_Scorecard_Threshold_Over_100000_Criteria_Should_Not_Overflow_The_Stack()
    {
        Scorecard<Row> scorecard = Scorecard.For<Row>();
        foreach (ISpecification<Row> leaf in Leaves(Operands))
            scorecard.Add(leaf, 1);

        CallOnStack(scorecard.AtLeast(1).Compile(), 1024 * 1024).ShouldBe((true, false));
    }

    // Control: a tree of a few thousand nodes is still compiled as one method.
    [Fact]
    public void Control_A_Xor_Chain_Of_500_Operands_Is_Compiled_As_One_Method()
    {
        Func<Row, bool> compiled = XorChain(500).Compile();

        EmbedsDelegates(compiled).ShouldBeFalse();
        compiled(new Row { Id = 499 }).ShouldBeTrue();
        compiled(new Row { Id = 500 }).ShouldBeFalse();
    }

    // Control: evaluation order and short-circuiting are kept across parts: the null check guards the conditions
    // after it, wherever the parts are cut.
    [Fact]
    public void Control_A_Guarded_Chain_Compiled_In_Parts_Keeps_Short_Circuiting()
    {
        ISpecification<string?> spec = Spec.Where<string?>(s => s != null);
        for (int i = 0; i < 20000; i++)
        {
            int length = i;
            spec = spec.And(Spec.Where<string?>(s => s!.Length != length + 1000000));
        }

        Func<string?, bool> compiled = spec.Compile();

        EmbedsDelegates(compiled).ShouldBeTrue();
        compiled(null).ShouldBeFalse();
        compiled("abc").ShouldBeTrue();
    }
}
