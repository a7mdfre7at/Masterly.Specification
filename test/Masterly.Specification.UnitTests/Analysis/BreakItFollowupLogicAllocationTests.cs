using System.Linq.Expressions;
using Shouldly;

namespace Masterly.Specification.UnitTests;

/// <summary>
/// break-it follow-ups FL3, FL4, FL5 and FL6: text that the diagnostics and analysis features write for a long or deep
/// specification. The integration heal found the first three allocating memory that grows with the square of the
/// length or depth. The class runs alone (IsolatedTestCollectionFactory), because it counts the process's allocations:
/// some of the walks continue on StackGuard's thread.
/// </summary>
public class BreakItFollowupLogicAllocationTests
{
    private sealed class Row
    {
        public int Id { get; set; }

        public int[] Ids { get; set; } = [];
    }

    private static readonly Row One = new() { Id = 1, Ids = [1] };

    // r => r.Id == 0 | r.Id == 1 | r.Id == 2 ... (BreakItP6LongConditionTests.IdIsOneOf)
    private static ISpecification<Row> IdIsOneOf(int count)
    {
        ParameterExpression row = Expression.Parameter(typeof(Row), "r");
        Expression id = Expression.Property(row, nameof(Row.Id));
        Expression body = Expression.Equal(id, Expression.Constant(0));
        for (int i = 1; i < count; i++)
            body = Expression.Or(body, Expression.Equal(id, Expression.Constant(i)));

        return Spec.Where(Expression.Lambda<Func<Row, bool>>(body, row));
    }

    // r => r.Ids.Any(i => i == 0 || i == 1 || ...): one condition, since the chain is inside the lambda passed to Any.
    private static ISpecification<Row> AnyIdIsOneOf(int count)
    {
        ParameterExpression item = Expression.Parameter(typeof(int), "i");
        Expression body = Expression.Equal(item, Expression.Constant(0));
        for (int i = 1; i < count; i++)
            body = Expression.OrElse(body, Expression.Equal(item, Expression.Constant(i)));

        ParameterExpression row = Expression.Parameter(typeof(Row), "r");
        Expression any = Expression.Call(typeof(Enumerable), nameof(Enumerable.Any), [typeof(int)],
            Expression.Property(row, nameof(Row.Ids)), Expression.Lambda<Func<int, bool>>(body, item));

        return Spec.Where(Expression.Lambda<Func<Row, bool>>(any, row));
    }

    // What the fluent builder produces: ((a OR b) AND c) OR d ..., a tree as deep as it is long.
    private static ISpecification<Row> AlternatingChain(int operands)
    {
        ISpecification<Row> leaf = Spec.Where<Row>(r => r.Id == 1);
        ISpecification<Row> spec = leaf;
        for (int i = 1; i < operands; i++)
            spec = i % 2 == 0 ? spec.And(leaf) : spec.Or(leaf);

        return spec;
    }

    private static long AllocatedBy(Action call)
    {
        long before = GC.GetTotalAllocatedBytes(true);
        call();
        return GC.GetTotalAllocatedBytes(true) - before;
    }

    // Control: the texts of short specifications, which the fixes must keep.
    [Fact]
    public void Control_The_Texts_Of_Short_Specifications()
    {
        IdIsOneOf(3).Evaluate(One).Details.Single().Condition.ShouldBe("Id == 0 Or Id == 1 Or Id == 2");
        AnyIdIsOneOf(3).Describe().ShouldBe("Ids.Any(i => i == 0 || i == 1 || i == 2)");
        AlternatingChain(4).Trace(One).ToString().ShouldBe(string.Join(Environment.NewLine,
            "[PASS] OR",
            "|-- [PASS] AND",
            "|   |-- [PASS] OR",
            "|   |   |-- [PASS] Id == 1  (Id = 1)",
            "|   |   `-- [PASS] Id == 1  (Id = 1)",
            "|   `-- [PASS] Id == 1  (Id = 1)",
            "`-- [PASS] Id == 1  (Id = 1)"));
    }

    // FL3: the heal measured 328 MB.
    [Fact]
    public void Evaluate_Of_A_Condition_Of_5000_Operands_Should_Allocate_Linearly()
    {
        ISpecification<Row> spec = IdIsOneOf(5000);
        spec.Evaluate(One);

        long allocated = AllocatedBy(() => spec.Evaluate(One).IsSatisfied.ShouldBeTrue());

        allocated.ShouldBeLessThan(64L * 1024 * 1024);
    }

    // FL4: the text itself grows with the square of the depth; building it should cost about twice its size
    // (the builder and the string), not the indentation of every line built again as separate strings.
    [Fact]
    public void ToString_Of_A_Deep_Trace_Should_Not_Allocate_Indentation_Strings()
    {
        SpecificationTrace trace = AlternatingChain(3000).Trace(One);
        int length = 0;

        long allocated = AllocatedBy(() => length = trace.ToString().Length);

        allocated.ShouldBeLessThan(3L * 2 * length);
    }

    // FL5: as the heal measured for a | chain before 430b152, the && / || text was built by concatenation.
    [Fact]
    public void Describe_Of_A_Long_Logical_Chain_In_A_Condition_Should_Allocate_Linearly()
    {
        ISpecification<Row> spec = AnyIdIsOneOf(10000);
        string text = string.Empty;

        long allocated = AllocatedBy(() => text = spec.Describe());

        text.ShouldEndWith("i == 9999)");
        allocated.ShouldBeLessThan(64L * 1024 * 1024);
    }

    // FL6: the Mermaid text of a plain tree is written on the caller's thread, as the trace's is (BI-6.13), so the
    // builder's chunks, the string and its trimmed copy (three times the text, two bytes a character) are allocated
    // there. When the walk continued on StackGuard's thread, most chunks were allocated on that thread instead.
    [Fact]
    public void ToMermaid_Of_A_Deep_Tree_Should_Be_Written_On_The_Callers_Thread()
    {
        ISpecification<Row> spec = AlternatingChain(20000);
        string text = string.Empty;
        long tree = 0;
        long mermaid = 0;

        Thread thread = new(() =>
        {
            spec.ToTree();
            spec.ToMermaid();

            long before = GC.GetAllocatedBytesForCurrentThread();
            spec.ToTree();
            tree = GC.GetAllocatedBytesForCurrentThread() - before;

            before = GC.GetAllocatedBytesForCurrentThread();
            text = spec.ToMermaid();
            mermaid = GC.GetAllocatedBytesForCurrentThread() - before;
        }, 512 * 1024);
        thread.Start();
        thread.Join();

        text.ShouldStartWith("flowchart TD");
        (mermaid - tree).ShouldBeGreaterThan(5L * text.Length);
    }
}
