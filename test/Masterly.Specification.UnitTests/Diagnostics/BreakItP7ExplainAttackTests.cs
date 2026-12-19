using System.Linq.Expressions;
using System.Runtime.ExceptionServices;
using Shouldly;

namespace Masterly.Specification.UnitTests;

/// <summary>
/// Break-it pass 7, area delete-and-analysis (b): Explain and Evaluate on deep shapes. Each test marked CRASH kills
/// the test host with a stack overflow, so it is run alone:
/// dotnet test test/Masterly.Specification.UnitTests -f net11.0 --filter "FullyQualifiedName~BreakItP7ExplainAttackTests.NAME"
/// </summary>
public class BreakItP7ExplainAttackTests
{
    private const int OneMegabyte = 1024 * 1024;

    private sealed class Row
    {
        public int Id { get; set; }

        public bool Active { get; set; }
    }

    private static TResult OnAThreadOf<TResult>(int stackSize, Func<TResult> action)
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

    // The classic PredicateBuilder: the second predicate is invoked with the parameters of the first.
    private static Expression<Func<Row, bool>> Or(Expression<Func<Row, bool>> left, Expression<Func<Row, bool>> right) =>
        Expression.Lambda<Func<Row, bool>>(Expression.OrElse(left.Body, Expression.Invoke(right, left.Parameters)), left.Parameters);

    private static Expression<Func<Row, bool>> And(Expression<Func<Row, bool>> left, Expression<Func<Row, bool>> right) =>
        Expression.Lambda<Func<Row, bool>>(Expression.AndAlso(left.Body, Expression.Invoke(right, left.Parameters)), left.Parameters);

    // Active && (Id == 0 || Id == 1 || ...), the list of ids built one by one and then nested in the outer predicate.
    private static ISpecification<Row> ActiveWithOneOfTheIds(int ids)
    {
        Expression<Func<Row, bool>> oneOf = r => false;
        for (int i = 0; i < ids; i++)
        {
            int id = i;
            oneOf = Or(oneOf, r => r.Id == id);
        }

        Expression<Func<Row, bool>> active = r => r.Active;
        return Spec.Where(And(active, oneOf));
    }

    // Control: the specification itself is sound at this size, and the tree-based features describe it.
    [Fact]
    public void Control_A_Predicate_Nested_With_Invoke_Is_Evaluated_And_Described()
    {
        ISpecification<Row> spec = ActiveWithOneOfTheIds(20_000);

        OnAThreadOf(OneMegabyte, () => spec.IsSatisfiedBy(new Row { Id = 19_999, Active = true })).ShouldBeTrue();
        OnAThreadOf(OneMegabyte, () => spec.Trace(new Row { Id = 19_999, Active = true }).IsSatisfied).ShouldBeTrue();
        OnAThreadOf(OneMegabyte, () => spec.Describe()).Length.ShouldBeGreaterThan(20_000);
    }

    // Control: the text of a short one.
    [Fact]
    public void Control_Explain_Of_A_Short_Predicate_Nested_With_Invoke()
    {
        ActiveWithOneOfTheIds(2).Explain().ShouldStartWith("(Active) AND (Invoke(");
    }

    // CRASH. Explain writes an Invoke node with Expression.ToString(), which recurses once per level with no guard.
    [Fact]
    public void Explain_Of_A_Long_Predicate_Nested_With_Invoke_Should_Not_Overflow_The_Stack()
    {
        ISpecification<Row> spec = ActiveWithOneOfTheIds(20_000);

        string text = OnAThreadOf(OneMegabyte, () => spec.Explain());

        text.ShouldStartWith("(Active) AND (");
    }

    // CRASH. Evaluate explains every condition it lists the same way.
    [Fact]
    public void Evaluate_Of_A_Long_Predicate_Nested_With_Invoke_Should_Not_Overflow_The_Stack()
    {
        ISpecification<Row> spec = ActiveWithOneOfTheIds(20_000);

        EvaluationResult result = OnAThreadOf(OneMegabyte, () => spec.Evaluate(new Row { Id = 19_999, Active = true }));

        result.IsSatisfied.ShouldBeTrue();
    }

    // CRASH. The same on the 512 KB thread the README names, with half the ids.
    [Fact]
    public void Explain_Of_A_Predicate_Of_Ten_Thousand_Ids_Nested_With_Invoke_Should_Not_Overflow_A_512_KB_Stack()
    {
        ISpecification<Row> spec = ActiveWithOneOfTheIds(10_000);

        string text = OnAThreadOf(512 * 1024, () => spec.Explain());

        text.ShouldStartWith("(Active) AND (");
    }

    // a.Xor(b.Xor(c.Xor(...))): the operands nest on the right.
    private static ISpecification<Row> RightNestedXor(int operands)
    {
        ISpecification<Row> spec = Spec.Where<Row>(r => r.Id > 0);
        for (int i = 1; i < operands; i++)
        {
            int id = i;
            spec = Spec.Where<Row>(r => r.Id > id).Xor(spec);
        }

        return spec;
    }

    // Control: Trace evaluates the same chain, operand by operand.
    [Fact]
    public void Control_Trace_Of_A_Right_Nested_Xor_Chain()
    {
        ISpecification<Row> spec = RightNestedXor(500);

        OnAThreadOf(OneMegabyte, () => spec.Trace(new Row { Id = 3 }).IsSatisfied).ShouldBeTrue();
    }

    // CRASH. The chain is one condition for Evaluate; the delegate compiled for it overflows the stack when called.
    [Fact]
    public void Evaluate_Of_A_Right_Nested_Xor_Chain_Of_500_Operands_Should_Not_Overflow_The_Stack()
    {
        ISpecification<Row> spec = RightNestedXor(500);

        EvaluationResult result = OnAThreadOf(OneMegabyte, () => spec.Evaluate(new Row { Id = 3 }));

        result.IsSatisfied.ShouldBeTrue();
    }

    // CRASH, outside this area: IsSatisfiedBy of the same chain, for comparison.
    [Fact]
    public void OutOfArea_IsSatisfiedBy_Of_A_Right_Nested_Xor_Chain_Of_500_Operands_Should_Not_Overflow_The_Stack()
    {
        ISpecification<Row> spec = RightNestedXor(500);

        OnAThreadOf(OneMegabyte, () => spec.IsSatisfiedBy(new Row { Id = 3 })).ShouldBeTrue();
    }

    // AtLeast(1, a, AtLeast(1, b, AtLeast(1, c, ...))).
    private static ISpecification<Row> NestedAtLeast(int levels)
    {
        ISpecification<Row> spec = Spec.Where<Row>(r => r.Id > 0);
        for (int i = 1; i < levels; i++)
            spec = Specifications.AtLeast(1, Spec.Where<Row>(r => r.Active), spec);

        return spec;
    }

    // Control: evaluated, traced and described at this depth.
    [Fact]
    public void Control_Nested_AtLeast_Is_Evaluated_And_Described()
    {
        ISpecification<Row> spec = NestedAtLeast(3000);

        OnAThreadOf(OneMegabyte, () => spec.IsSatisfiedBy(new Row { Id = 3 })).ShouldBeTrue();
        OnAThreadOf(OneMegabyte, () => spec.Trace(new Row { Id = 3 }).IsSatisfied).ShouldBeTrue();
        OnAThreadOf(OneMegabyte, () => spec.Describe()).ShouldStartWith("AT LEAST 1 OF (");
    }

    // CRASH. Explain asks the composite for its expression, which is built by unguarded recursion.
    [Fact]
    public void Explain_Of_AtLeast_Nested_3000_Levels_Should_Not_Overflow_The_Stack()
    {
        ISpecification<Row> spec = NestedAtLeast(3000);

        OnAThreadOf(OneMegabyte, () => spec.Explain()).ShouldNotBeEmpty();
    }

    // CRASH.
    [Fact]
    public void Evaluate_Of_AtLeast_Nested_3000_Levels_Should_Not_Overflow_The_Stack()
    {
        ISpecification<Row> spec = NestedAtLeast(3000);

        OnAThreadOf(OneMegabyte, () => spec.Evaluate(new Row { Id = 3 })).IsSatisfied.ShouldBeTrue();
    }
}
