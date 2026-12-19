using System.Linq.Expressions;
using Shouldly;

namespace Masterly.Specification.UnitTests;

/// <summary>
/// Chains of &amp;&amp; / || are compared and evaluated with an explicit stack; what still recurses moves to a
/// dedicated thread when the stack runs low.
/// </summary>
public class BreakItP3FixCoverageLongChainTests
{
    private const int Depth = 5000;

    private sealed class Row
    {
        public int A { get; set; }
        public int B { get; set; }
        public Tri Tri { get; set; }
    }

    // A type with its own && through "&", "true" and "false", and a second method that can stand in for "&".
    private readonly struct Tri(bool on)
    {
        public bool On => on;

        public static Tri operator &(Tri left, Tri right) => new(left.On && right.On);

        public static Tri Both(Tri left, Tri right) => new(left.On && right.On);

        public static bool operator true(Tri value) => value.On;

        public static bool operator false(Tri value) => !value.On;
    }

    private sealed class Throwing
    {
        public override string ToString() => throw new InvalidOperationException("no text");
    }

    private static ISpecification<Row> Where(Expression<Func<Row, bool>> expression) => Spec.Where(expression);

    private static ISpecification<Row> TriAnd(string method)
    {
        ParameterExpression row = Expression.Parameter(typeof(Row), "r");
        Expression tri = Expression.Property(row, nameof(Row.Tri));
        Expression junction = Expression.AndAlso(tri, tri, typeof(Tri).GetMethod(method)!);
        return Spec.Where(Expression.Lambda<Func<Row, bool>>(Expression.Property(junction, nameof(Tri.On)), row));
    }

    private static ISpecification<Row> Chain(object first)
    {
        ParameterExpression row = Expression.Parameter(typeof(Row), "r");
        Expression body = Expression.Equal(Expression.Constant(first, typeof(object)), Expression.Constant(null));
        for (int i = 1; i < Depth; i++)
            body = Expression.OrElse(body, Expression.Equal(Expression.Property(row, nameof(Row.A)), Expression.Constant(i)));

        return Spec.Where(Expression.Lambda<Func<Row, bool>>(body, row));
    }

    private static T OnSmallStack<T>(Func<T> action)
    {
        T result = default!;
        Exception? failure = null;
        Thread thread = new(() =>
        {
            try
            {
                result = action();
            }
            catch (Exception exception)
            {
                failure = exception;
            }
        }, 256 * 1024);
        thread.Start();
        thread.Join();

        if (failure is not null)
            throw failure;

        return result;
    }

    [Fact]
    public void IsStructurallyEqualTo_Should_Tell_Junctions_Of_Different_Kinds_Apart()
    {
        Where(r => (r.A == 1 && r.B == 2) && r.A == 3)
            .IsStructurallyEqualTo(Where(r => (r.A == 1 || r.B == 2) && r.A == 3))
            .ShouldBeFalse();
    }

    [Fact]
    public void IsStructurallyEqualTo_Should_Tell_Different_Conditions_Of_A_Junction_Apart()
    {
        Where(r => r.A == 1 && r.B == 2).IsStructurallyEqualTo(Where(r => r.A == 1 && r.B == 3)).ShouldBeFalse();
        Where(r => r.A == 1 && r.B == 2).IsStructurallyEqualTo(Where(r => r.A == 1 && r.B == 2)).ShouldBeTrue();
    }

    [Fact]
    public void IsStructurallyEqualTo_Should_Tell_Junctions_With_Different_Operators_Apart()
    {
        TriAnd("op_BitwiseAnd").IsStructurallyEqualTo(TriAnd(nameof(Tri.Both))).ShouldBeFalse();
        TriAnd("op_BitwiseAnd").IsStructurallyEqualTo(TriAnd("op_BitwiseAnd")).ShouldBeTrue();
    }

    [Fact]
    public void Explain_Should_Continue_A_Long_Chain_On_A_Dedicated_Thread()
    {
        ISpecification<Row> chain = Chain("x");

        OnSmallStack(() => chain.Explain()).ShouldEndWith("(A == 4999)");
    }

    [Fact]
    public void Explain_Should_Rethrow_What_Failed_On_The_Dedicated_Thread()
    {
        ISpecification<Row> chain = Chain(new Throwing());

        Should.Throw<InvalidOperationException>(() => OnSmallStack(() => chain.Explain())).Message.ShouldBe("no text");
    }
}
