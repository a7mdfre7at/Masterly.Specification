using System.Linq.Expressions;
using Shouldly;

namespace Masterly.Specification.UnitTests;

/// <summary>
/// break-it pass 4, area logic-p3-fixes: long specifications that are not a left-nested chain of one kind.
/// Every specification here is evaluated first with IsSatisfiedBy, which works; the tree-based feature that
/// follows overflows the stack, which kills the test host. Run one test at a time.
/// </summary>
public class BreakItP4DeepShapeTests
{
    // The size the pass-3 tests use for a left-nested chain (BreakItP3DeepTreeTests).
    private const int Operands = 2000;

    private sealed class Row
    {
        public int Id { get; set; }
    }

    private static readonly Row One = new() { Id = 1 };

    private static ISpecification<Row> Leaf(int i)
    {
        int id = -i - 1;
        return Spec.Where<Row>(r => r.Id != id);
    }

    private static ISpecification<Row> Checked(ISpecification<Row> spec)
    {
        // The specification itself is fine: it builds its expression and evaluates.
        spec.IsSatisfiedBy(One).ShouldBeTrue();
        return spec;
    }

    // ---------------------------------------------------------------- 1. an And chain nested on the right

    // rule.And(rest): the chain grows by putting the new rule first.
    private static ISpecification<Row> RightNestedAnd()
    {
        ISpecification<Row> spec = Leaf(0);
        for (int i = 1; i < Operands; i++)
            spec = Leaf(i).And(spec);

        return Checked(spec);
    }

    [Fact]
    public void Right_Nested_And_Chain_Trace_Should_Not_Overflow_The_Stack()
    {
        RightNestedAnd().Trace(One).IsSatisfied.ShouldBeTrue();
    }

    [Fact]
    public void Right_Nested_And_Chain_Describe_Should_Not_Overflow_The_Stack()
    {
        RightNestedAnd().Describe().Split(" AND ").Length.ShouldBe(Operands);
    }

    [Fact]
    public void Right_Nested_And_Chain_ToTreeString_Should_Not_Overflow_The_Stack()
    {
        RightNestedAnd().ToTreeString().ShouldStartWith("AND");
    }

    // ---------------------------------------------------------------- 2. And and Or mixed

    private static ISpecification<Row> AlternatingChain()
    {
        ISpecification<Row> spec = Leaf(0);
        for (int i = 1; i < Operands; i++)
            spec = i % 2 == 0 ? spec.And(Leaf(i)) : spec.Or(Leaf(i));

        return Checked(spec);
    }

    // The fluent builder accumulates left to right, so And / Or alternate the same way.
    private static ISpecification<Row> BuilderChain()
    {
        SpecificationBuilder<Row> builder = Spec.For<Row>().Where(r => r.Id != -1);
        for (int i = 1; i < Operands; i++)
            builder = i % 2 == 0 ? builder.And(Leaf(i)) : builder.Or(Leaf(i));

        return Checked(builder.Build());
    }

    // Two conditions only, so Analyze has a truth table of four rows to build.
    private static ISpecification<Row> AlternatingChainOfTwoConditions()
    {
        ISpecification<Row> a = Spec.Where<Row>(r => r.Id != -1);
        ISpecification<Row> b = Spec.Where<Row>(r => r.Id != -2);
        ISpecification<Row> spec = a;
        for (int i = 1; i < Operands; i++)
            spec = i % 2 == 0 ? spec.And(a) : spec.Or(b);

        return Checked(spec);
    }

    [Fact]
    public void Alternating_And_Or_Chain_Trace_Should_Not_Overflow_The_Stack()
    {
        AlternatingChain().Trace(One).IsSatisfied.ShouldBeTrue();
    }

    [Fact]
    public void Alternating_And_Or_Chain_Describe_Should_Not_Overflow_The_Stack()
    {
        AlternatingChain().Describe().ShouldContain(" OR ");
    }

    [Fact]
    public void Builder_Chain_Trace_Should_Not_Overflow_The_Stack()
    {
        BuilderChain().Trace(One).IsSatisfied.ShouldBeTrue();
    }

    [Fact]
    public void Builder_Chain_ToTreeString_Should_Not_Overflow_The_Stack()
    {
        BuilderChain().ToTreeString().ShouldNotBeEmpty();
    }

    [Fact]
    public void Alternating_And_Or_Chain_Analyze_Should_Not_Overflow_The_Stack()
    {
        AlternatingChainOfTwoConditions().Analyze().Conditions.Count.ShouldBe(2);
    }

    // ---------------------------------------------------------------- 3. a chain through a wrapper or another operator

    private sealed class BothSpecification(ISpecification<Row> left, ISpecification<Row> right)
        : AndSpecification<Row>(left, right);

    private static ISpecification<Row> Chain(Func<ISpecification<Row>, ISpecification<Row>, ISpecification<Row>> step)
    {
        ISpecification<Row> spec = Leaf(0);
        for (int i = 1; i < Operands; i++)
            spec = step(spec, Leaf(i));

        return Checked(spec);
    }

    [Fact]
    public void Chain_Of_Named_Steps_Trace_Should_Not_Overflow_The_Stack()
    {
        Chain((chain, next) => chain.And(next).Named("step")).Trace(One).IsSatisfied.ShouldBeTrue();
    }

    [Fact]
    public void Chain_Of_Cached_Steps_Describe_Should_Not_Overflow_The_Stack()
    {
        Chain((chain, next) => chain.And(next).Cached()).Describe().ShouldContain(" AND ");
    }

    [Fact]
    public void Chain_Of_User_Defined_Junctions_Trace_Should_Not_Overflow_The_Stack()
    {
        Chain((chain, next) => new BothSpecification(chain, next)).Trace(One).IsSatisfied.ShouldBeTrue();
    }

    [Fact]
    public void Chain_Of_AndNot_Trace_Should_Not_Overflow_The_Stack()
    {
        Chain((chain, next) => chain.AndNot(next.Not())).Trace(One).IsSatisfied.ShouldBeTrue();
    }

    [Fact]
    public void Chain_Through_Negations_ToTreeString_Should_Not_Overflow_The_Stack()
    {
        Chain((chain, next) => chain.And(next).Not().Not()).ToTreeString().ShouldNotBeEmpty();
    }

    // ---------------------------------------------------------------- 4. one expression, no library composite

    // What a class-based specification or Spec.Where returns when it builds a long mixed predicate itself.
    private static ISpecification<Row> Predicate(Func<Expression, Expression, int, Expression> step)
    {
        ParameterExpression row = Expression.Parameter(typeof(Row), "r");
        Expression id = Expression.Property(row, nameof(Row.Id));
        Expression body = Expression.NotEqual(id, Expression.Constant(-1));
        for (int i = 1; i < Operands; i++)
            body = step(body, Expression.NotEqual(id, Expression.Constant(-i - 1)), i);

        return Checked(Spec.Where(Expression.Lambda<Func<Row, bool>>(body, row)));
    }

    [Fact]
    public void Expression_Of_Alternating_Junctions_Trace_Should_Not_Overflow_The_Stack()
    {
        Predicate((body, next, i) => i % 2 == 0
                ? Expression.AndAlso(body, next)
                : Expression.OrElse(body, next))
            .Trace(One).IsSatisfied.ShouldBeTrue();
    }

    [Fact]
    public void Expression_Of_Negated_Junctions_Describe_Should_Not_Overflow_The_Stack()
    {
        Predicate((body, next, _) => Expression.Not(Expression.Not(Expression.AndAlso(body, next))))
            .Describe().ShouldNotBeEmpty();
    }

    // Control: Evaluate, which pass 3 made iterative, handles the same two expressions.
    [Fact]
    public void Control_Evaluate_Handles_The_Same_Expressions()
    {
        Predicate((body, next, i) => i % 2 == 0
                ? Expression.AndAlso(body, next)
                : Expression.OrElse(body, next))
            .Evaluate(One).IsSatisfied.ShouldBeTrue();

        Predicate((body, next, _) => Expression.Not(Expression.Not(Expression.AndAlso(body, next))))
            .Evaluate(One).IsSatisfied.ShouldBeTrue();
    }

    // Control: every specification above is built and evaluated without trouble.
    [Fact]
    public void Control_Every_Shape_Evaluates()
    {
        RightNestedAnd();
        AlternatingChain();
        BuilderChain();
        AlternatingChainOfTwoConditions();
        Chain((chain, next) => chain.And(next).Named("step"));
        Chain((chain, next) => chain.And(next).Cached());
        Chain((chain, next) => new BothSpecification(chain, next));
        Chain((chain, next) => chain.AndNot(next.Not()));
        Chain((chain, next) => chain.And(next).Not().Not());
    }
}
