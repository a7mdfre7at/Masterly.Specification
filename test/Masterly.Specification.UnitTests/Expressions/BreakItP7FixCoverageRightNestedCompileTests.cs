using System.Linq.Expressions;
using System.Runtime.ExceptionServices;
using Shouldly;

namespace Masterly.Specification.UnitTests;

/// <summary>
/// break-it P7 fix (BI-7.1): ExpressionPartitioner also cuts a subtree into a part once it would leave more than
/// <c>PendingLimit</c> values pending on the evaluation stack, whatever the size of the tree. These are the shapes
/// besides a right-nested Xor chain that nest pending values, each called on a 256 KB stack and checked against the
/// interpreted expression, and the trees the rule must leave whole.
/// </summary>
public class BreakItP7FixCoverageRightNestedCompileTests
{
    private const int SmallStack = 256 * 1024;

    private sealed class Row
    {
        public int Id { get; set; }
    }

    private static ISpecification<Row> Leaf(int id) => Spec.Where<Row>(r => r.Id == id);

    private static bool Visit(List<int> log, int id, Row row)
    {
        log.Add(id);
        return row.Id == id;
    }

    // Xor alternating with And, and with Or over a negation, all nested on the right.
    private static ISpecification<Row> Alternating(int operands, Func<int, ISpecification<Row>> leaf)
    {
        ISpecification<Row> spec = leaf(operands);
        for (int i = operands - 1; i >= 0; i--)
        {
            spec = (i % 3) switch
            {
                0 => leaf(i).Xor(spec),
                1 => leaf(i).And(spec),
                _ => leaf(i).Or(spec.Not())
            };
        }

        return spec;
    }

    // Exactly(1, a, Exactly(1, b, ...)): a sum of conditionals inside a conditional, at every level.
    private static ISpecification<Row> NestedExactly(int levels)
    {
        ISpecification<Row> spec = Leaf(levels);
        for (int i = levels - 1; i >= 0; i--)
            spec = Specifications.Exactly(1, Leaf(i), spec);

        return spec;
    }

    // r => (r.Id == 0 ? 1 : 0) + ((r.Id == 1 ? 1 : 0) + (... + 0)) == 1, as a user could write it.
    private static ISpecification<Row> RightNestedSum(int terms)
    {
        ParameterExpression row = Expression.Parameter(typeof(Row), "r");
        Expression sum = Expression.Constant(0);
        for (int i = terms - 1; i >= 0; i--)
        {
            Expression test = Expression.Equal(Expression.Property(row, nameof(Row.Id)), Expression.Constant(i));
            sum = Expression.Add(Expression.Condition(test, Expression.Constant(1), Expression.Constant(0)), sum);
        }

        return Spec.Where(Expression.Lambda<Func<Row, bool>>(Expression.Equal(sum, Expression.Constant(1)), row));
    }

    private static TResult OnStack<TResult>(int stackSize, Func<TResult> action)
    {
        TResult result = default!;
        ExceptionDispatchInfo? failure = null;
        Thread thread = new(() =>
        {
            try
            {
                result = action();
            }
            catch (Exception exception)
            {
                failure = ExceptionDispatchInfo.Capture(exception);
            }
        }, stackSize);
        thread.Start();
        thread.Join();
        failure?.Throw();
        return result;
    }

    // The constants of the compiled lambda's closure include the parts' delegates.
    private static bool EmbedsDelegates(Delegate compiled) =>
        compiled.Target?.GetType().GetField("Constants")?.GetValue(compiled.Target) is object[] constants
            && constants.Any(static c => c is Delegate);

    public static TheoryData<string> Shapes => ["alternating", "exactly", "sum"];

    private static ISpecification<Row> Shape(string shape) => shape switch
    {
        "alternating" => Alternating(600, Leaf),
        "exactly" => NestedExactly(300),
        _ => RightNestedSum(400)
    };

    [Theory]
    [MemberData(nameof(Shapes))]
    public void A_Shape_That_Nests_Pending_Values_Should_Evaluate_On_A_Small_Stack(string shape)
    {
        ISpecification<Row> spec = Shape(shape);
        Func<Row, bool> interpreted = spec.ToExpression().Compile(preferInterpretation: true);
        Func<Row, bool> compiled = spec.Compile();
        Row[] rows = [new() { Id = -1 }, new() { Id = 0 }, new() { Id = 1 }, new() { Id = 2 }, new() { Id = 150 }, new() { Id = 299 }];

        EmbedsDelegates(compiled).ShouldBeTrue();
        foreach (Row row in rows)
        {
            OnStack(SmallStack, () => compiled(row)).ShouldBe(interpreted(row));
            OnStack(SmallStack, () => spec.IsSatisfiedBy(row)).ShouldBe(interpreted(row));
        }
    }

    // Parts keep the evaluation order and the short-circuiting of And and Or.
    [Fact]
    public void A_Tree_Cut_By_Pending_Values_Should_Evaluate_Its_Operands_In_The_Same_Order()
    {
        List<int> log = [];
        ISpecification<Row> spec = Alternating(600, id => Spec.Where<Row>(r => Visit(log, id, r)));
        Func<Row, bool> compiled = spec.Compile();
        Func<Row, bool> interpreted = spec.ToExpression().Compile(preferInterpretation: true);

        foreach (int id in new[] { -1, 0, 1, 4, 301 })
        {
            log.Clear();
            bool expected = interpreted(new Row { Id = id });
            List<int> expectedOrder = [.. log];
            log.Clear();

            OnStack(SmallStack, () => compiled(new Row { Id = id })).ShouldBe(expected);
            log.ShouldBe(expectedOrder);
        }
    }

    // Control: an everyday tree deeper than the limit, but with nothing pending, is still one method.
    [Fact]
    public void A_Deep_Tree_With_Nothing_Pending_Should_Be_Compiled_Whole()
    {
        ISpecification<Row> spec = Leaf(0);
        for (int i = 1; i < 40; i++)
            spec = spec.Or(Leaf(i));

        Func<Row, bool> compiled = spec.Compile();

        EmbedsDelegates(compiled).ShouldBeFalse();
        compiled(new Row { Id = 39 }).ShouldBeTrue();
        compiled(new Row { Id = 40 }).ShouldBeFalse();
    }

    public static bool HasLength(int length, ReadOnlySpan<char> text) => text.Length == length;

    // A subtree of a ref struct type cannot be a part's result, so it stays in place with one value too many pending:
    // the test leaves ten values pending, one more is pending beside the conditional.
    [Fact]
    public void A_Ref_Struct_Operand_With_Too_Much_Pending_Should_Stay_In_Place()
    {
        ParameterExpression row = Expression.Parameter(typeof(Row), "r");
        Expression test = Expression.Equal(Expression.Property(row, nameof(Row.Id)), Expression.Constant(1));
        for (int i = 0; i < 9; i++)
            test = Expression.NotEqual(Expression.Constant(false), test);

        System.Reflection.MethodInfo asSpan = typeof(MemoryExtensions).GetMethod(nameof(MemoryExtensions.AsSpan), [typeof(string)])!;
        Expression span = Expression.Condition(test,
            Expression.Call(asSpan, Expression.Constant("a")), Expression.Call(asSpan, Expression.Constant("bb")));
        Expression body = Expression.Equal(Expression.Constant(1), span, false, typeof(BreakItP7FixCoverageRightNestedCompileTests).GetMethod(nameof(HasLength)));
        ISpecification<Row> spec = Spec.Where(Expression.Lambda<Func<Row, bool>>(body, row));

        Func<Row, bool> compiled = spec.Compile();

        EmbedsDelegates(compiled).ShouldBeFalse();
        compiled(new Row { Id = 1 }).ShouldBeTrue();
        compiled(new Row { Id = 2 }).ShouldBeFalse();
    }
}
