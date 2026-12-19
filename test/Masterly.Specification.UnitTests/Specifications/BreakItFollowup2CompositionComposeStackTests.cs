using System.Diagnostics;
using System.Linq.Expressions;
using System.Runtime.CompilerServices;
using Shouldly;

namespace Masterly.Specification.UnitTests;

/// <summary>
/// break-it follow-ups round 2, composition lane (FC8): And / Or walk a user's operand with ExpressionFuncExtender's
/// visitors (ProviderValueFinder, ParameterFinder, LambdaDeclarationFinder) and ParameterRebinder, which recursed with
/// no stack guard, so an operand thousands of levels deep overflowed the stack and killed the test host.
/// </summary>
public class BreakItFollowup2CompositionComposeStackTests(ITestOutputHelper output)
{
    private sealed class Row
    {
        public int Id { get; set; }
    }

    private const int Depth = 20_000;

    // r => r.Id == 0 + 0 + ... + 0
    private static Expression<Func<Row, bool>> DeepSum()
    {
        ParameterExpression row = Expression.Parameter(typeof(Row), "r");
        Expression sum = Expression.Constant(0);
        for (int i = 0; i < Depth; i++)
            sum = Expression.Add(sum, Expression.Constant(0));

        return Expression.Lambda<Func<Row, bool>>(Expression.Equal(Expression.Property(row, nameof(Row.Id)), sum), row);
    }

    // r => r.Id == 0 || r.Id == 1 || ... built by hand, left-deep.
    private static Expression<Func<Row, bool>> DeepOrElse()
    {
        ParameterExpression row = Expression.Parameter(typeof(Row), "r");
        Expression id = Expression.Property(row, nameof(Row.Id));
        Expression body = Expression.Equal(id, Expression.Constant(0));
        for (int i = 1; i < Depth; i++)
            body = Expression.OrElse(body, Expression.Equal(id, Expression.Constant(i)));

        return Expression.Lambda<Func<Row, bool>>(body, row);
    }

    // r => Enumerable.Contains(true ? ids : true ? ids : ..., r.Id): the sequence argument is walked for a parameter.
    private static Expression<Func<Row, bool>> ContainsInADeepSequence()
    {
        ParameterExpression row = Expression.Parameter(typeof(Row), "r");
        Expression ids = Expression.Constant(new List<int> { 1, 2 }, typeof(IEnumerable<int>));
        Expression sequence = ids;
        for (int i = 0; i < Depth; i++)
            sequence = Expression.Condition(Expression.Constant(true), ids, sequence, typeof(IEnumerable<int>));

        return Expression.Lambda<Func<Row, bool>>(
            Expression.Call(typeof(Enumerable), nameof(Enumerable.Contains), [typeof(int)], sequence, Expression.Property(row, nameof(Row.Id))), row);
    }

    private static void OnAThreadOf(int stackSize, Action call)
    {
        Exception? failure = null;
        Thread thread = new(() =>
        {
            try
            {
                call();
            }
            catch (Exception exception)
            {
                failure = exception;
            }
        }, stackSize);
        thread.Start();
        thread.Join();
        failure.ShouldBeNull();
    }

    // Recurses until the stack runs low, then runs the action there.
    private static int RunWithTheStackLow(Action action)
    {
        if (!RuntimeHelpers.TryEnsureSufficientExecutionStack())
        {
            action();
            return 0;
        }

        return RunWithTheStackLow(action) + 1;
    }

    [Fact]
    public void And_With_A_Deep_Second_Operand_On_A_512KB_Thread_Should_Not_Overflow_The_Stack()
    {
        Expression<Func<Row, bool>> first = r => r.Id >= 0;
        Expression<Func<Row, bool>> deep = DeepSum();

        OnAThreadOf(512 * 1024, () => first.And(deep).Body.NodeType.ShouldBe(ExpressionType.AndAlso));
    }

    [Fact]
    public void Or_With_A_Deep_OrElse_Second_Operand_On_A_512KB_Thread_Should_Not_Overflow_The_Stack()
    {
        Expression<Func<Row, bool>> first = r => r.Id < 0;
        Expression<Func<Row, bool>> deep = DeepOrElse();

        OnAThreadOf(512 * 1024, () => first.Or(deep).Body.NodeType.ShouldBe(ExpressionType.OrElse));
    }

    // The second operand passes a captured query, so the merged lambda takes fresh parameters and the deep first
    // operand is rebound too.
    [Fact]
    public void Or_With_A_Deep_First_Operand_On_A_512KB_Thread_Should_Not_Overflow_The_Stack()
    {
        IQueryable<int> ids = new[] { 1 }.AsQueryable();
        Expression<Func<Row, bool>> deep = DeepOrElse();
        Expression<Func<Row, bool>> second = r => ids.Any();

        OnAThreadOf(512 * 1024, () => deep.Or(second).Parameters[0].ShouldNotBeSameAs(deep.Parameters[0]));
    }

    // The first operand is a merged lambda with its own parameters, so the second is walked reading the values it holds.
    [Fact]
    public void And_Of_A_Merged_Lambda_With_A_Deep_Second_Operand_On_A_512KB_Thread_Should_Not_Overflow_The_Stack()
    {
        IQueryable<int> ids = new[] { 1 }.AsQueryable();
        Expression<Func<Row, bool>> merged = ((Expression<Func<Row, bool>>)(r => r.Id >= 0)).And(r => ids.Any());
        Expression<Func<Row, bool>> deep = DeepSum();

        OnAThreadOf(512 * 1024, () => merged.And(deep).Parameters[0].ShouldBeSameAs(merged.Parameters[0]));
    }

    [Fact]
    public void And_With_A_Deep_Sequence_Argument_On_A_512KB_Thread_Should_Not_Overflow_The_Stack()
    {
        Expression<Func<Row, bool>> first = r => r.Id >= 0;
        Expression<Func<Row, bool>> deep = ContainsInADeepSequence();

        OnAThreadOf(512 * 1024, () => first.And(deep).Body.NodeType.ShouldBe(ExpressionType.AndAlso));
    }

    // A walk that finds the stack low continues on one thread with a large stack; it does not start one per node.
    // On a thread whose stack is nearly used up, both operands deep, so every walk of Compose starts there.
    [Fact]
    public void And_Of_Deep_Operands_From_A_Stack_That_Is_Nearly_Used_Up_Should_Not_Start_A_Thread_Per_Node()
    {
        IQueryable<int> ids = new[] { 1 }.AsQueryable();
        Expression<Func<Row, bool>> deep = DeepOrElse().Or(r => ids.Any());
        Expression<Func<Row, bool>> deepSum = DeepSum();
        TimeSpan elapsed = TimeSpan.Zero;

        OnAThreadOf(1024 * 1024, () => RunWithTheStackLow(() =>
        {
            Stopwatch watch = Stopwatch.StartNew();
            Expression<Func<Row, bool>> combined = deep.And(deepSum).And(DeepOrElse());
            elapsed = watch.Elapsed;
            combined.Body.NodeType.ShouldBe(ExpressionType.AndAlso);
        }));

        output.WriteLine($"composed in {elapsed.TotalMilliseconds:N0} ms");
        elapsed.ShouldBeLessThan(TimeSpan.FromSeconds(5));
    }
    // A fold of shallow operands on a stack that is nearly used up: about 2 ms, as on an ample stack; about 570 ms when
    // every walk of every Compose started a thread (net11.0).
    [Fact]
    public void A_Fold_Of_Shallow_Operands_On_A_Stack_That_Is_Nearly_Used_Up_Should_Not_Start_A_Thread_Per_Operand()
    {
        ISpecification<Row> chain = Spec.Where<Row>(r => r.Id >= 0);
        for (int i = 1; i < 999; i++)
            chain = chain.And(Spec.Where<Row>(r => r.Id >= 0));

        chain.ToExpression();
        Stopwatch watch = Stopwatch.StartNew();
        chain.ToExpression();
        TimeSpan ample = watch.Elapsed;
        TimeSpan low = TimeSpan.Zero;

        OnAThreadOf(1024 * 1024, () => RunWithTheStackLow(() =>
        {
            Stopwatch lowWatch = Stopwatch.StartNew();
            chain.ToExpression();
            low = lowWatch.Elapsed;
        }));

        output.WriteLine($"ample stack {ample.TotalMilliseconds:N1} ms, low stack {low.TotalMilliseconds:N1} ms");
        low.ShouldBeLessThan(ample * 5 + TimeSpan.FromMilliseconds(100));
    }
}
