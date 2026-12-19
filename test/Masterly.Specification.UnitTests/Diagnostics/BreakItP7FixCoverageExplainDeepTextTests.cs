using System.Linq.Expressions;
using System.Runtime.ExceptionServices;
using Shouldly;

namespace Masterly.Specification.UnitTests;

/// <summary>
/// The nodes that Explain, Evaluate and Describe write with the expression's own text: a short one reads as before, a
/// deep one is written on a stack sized for its depth.
/// </summary>
public class BreakItP7FixCoverageExplainDeepTextTests
{
    private const int OneMegabyte = 1024 * 1024;

    private const int Depth = 20_000;

    private sealed class Row
    {
        public int Id { get; set; }

        public bool Active { get; set; }
    }

    private sealed class Box
    {
        public bool Flag { get; set; }
    }

    private static readonly ParameterExpression Parameter = Expression.Parameter(typeof(Row), "r");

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

    // r.Id == 0 || r.Id == 1 || ..., built one term at a time.
    private static Expression OneOfTheIds(int ids)
    {
        Expression body = Expression.Constant(false);
        MemberExpression id = Expression.Property(Parameter, nameof(Row.Id));
        for (int i = 0; i < ids; i++)
            body = Expression.OrElse(body, Expression.Equal(id, Expression.Constant(i)));

        return body;
    }

    private static ISpecification<Row> Where(Expression body) => Spec.Where(Expression.Lambda<Func<Row, bool>>(body, Parameter));

    [Fact]
    public void Explain_Of_A_Short_Invoke_Should_Read_As_Its_Own_Text()
    {
        InvocationExpression invoke = Expression.Invoke(Expression.Lambda<Func<Row, bool>>(OneOfTheIds(2), Parameter), Parameter);

        Where(invoke).Explain().ShouldBe(invoke.ToString());
    }

    [Fact]
    public void Explain_Of_A_Long_Chain_Under_A_TypeIs_Should_Not_Overflow_The_Stack()
    {
        // (object)(r.Id == 0 || ...) is bool
        ISpecification<Row> spec = Where(Expression.TypeIs(Expression.Convert(OneOfTheIds(Depth), typeof(object)), typeof(bool)));

        OnAThreadOf(OneMegabyte, () => spec.Explain()).ShouldStartWith("(Convert(((((");
    }

    [Fact]
    public void Evaluate_Of_A_Long_Chain_Under_A_NewArrayInit_Should_Not_Overflow_The_Stack()
    {
        // new[] { r.Id == 0 || ... }.Contains(true)
        Expression array = Expression.NewArrayInit(typeof(bool), OneOfTheIds(Depth));
        ISpecification<Row> spec = Where(Expression.Call(typeof(Enumerable), nameof(Enumerable.Contains), [typeof(bool)], array, Expression.Constant(true)));

        EvaluationResult result = OnAThreadOf(OneMegabyte, () => spec.Evaluate(new Row { Id = Depth - 1 }));

        result.IsSatisfied.ShouldBeTrue();
        result.Details.Single().Condition.ShouldStartWith("Contains(new [] {");
    }

    [Fact]
    public void Describe_Of_A_Long_Chain_Under_A_MemberInit_Should_Not_Overflow_The_Stack()
    {
        // new Box { Flag = r.Id == 0 || ... }.Flag, which the formatter writes with the expression's own text.
        MemberInitExpression box = Expression.MemberInit(Expression.New(typeof(Box)),
            Expression.Bind(typeof(Box).GetProperty(nameof(Box.Flag))!, OneOfTheIds(Depth)));
        ISpecification<Row> spec = Where(Expression.Property(box, nameof(Box.Flag)));

        OnAThreadOf(OneMegabyte, () => spec.Describe()).ShouldStartWith("new Box() {Flag = ");
    }

    [Fact]
    public void Describe_Of_A_Short_MemberInit_Should_Read_As_Its_Own_Text()
    {
        MemberInitExpression box = Expression.MemberInit(Expression.New(typeof(Box)),
            Expression.Bind(typeof(Box).GetProperty(nameof(Box.Flag))!, Expression.Property(Parameter, nameof(Row.Active))));

        Where(Expression.Property(box, nameof(Box.Flag))).Describe().ShouldBe(box + ".Flag");
    }
}
