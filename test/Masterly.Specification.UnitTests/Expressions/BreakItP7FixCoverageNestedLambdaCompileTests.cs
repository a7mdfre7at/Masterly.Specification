using System.Collections;
using System.Linq.Expressions;
using System.Reflection;
using System.Runtime.ExceptionServices;
using Shouldly;

namespace Masterly.Specification.UnitTests;

/// <summary>
/// break-it P7 fix (BI-7.13): ExpressionPartitioner also partitions the body of a lambda compiled with the tree, such as
/// the predicate of Enumerable.Any, its parts taking the parameters of the enclosing lambdas too. These are the shapes
/// around ForAny / ForAll that the fix reaches, and the lambdas it must leave as written.
/// </summary>
public class BreakItP7FixCoverageNestedLambdaCompileTests
{
    private const int SmallStack = 256 * 1024;

    private sealed class Row
    {
        public int Id { get; set; }

        public List<Row> Children { get; set; } = [];
    }

    private sealed class Basket
    {
        public int Target { get; set; }

        public List<Row> Rows { get; set; } = [];

        public Row Spare { get; set; } = new();

        public IQueryable<Row> Query { get; set; } = null!;
    }

    private sealed class Shop
    {
        public List<Basket> Baskets { get; set; } = [];
    }

    // An IQueryable whose provider records the expression it is asked to execute.
    private sealed class RecordingQuery : IQueryable<Row>, IQueryProvider
    {
        public Expression? Recorded { get; private set; }

        public Type ElementType => typeof(Row);

        public Expression Expression => Expression.Constant(this);

        public IQueryProvider Provider => this;

        public IEnumerator<Row> GetEnumerator() => throw new NotSupportedException();

        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

        public IQueryable CreateQuery(Expression expression) => throw new NotSupportedException();

        public IQueryable<TElement> CreateQuery<TElement>(Expression expression) => throw new NotSupportedException();

        public object Execute(Expression expression) => throw new NotSupportedException();

        public TResult Execute<TResult>(Expression expression)
        {
            Recorded = expression;
            return (TResult)(object)true;
        }
    }

    private sealed class InvokeFinder : ExpressionVisitor
    {
        internal bool Found { get; private set; }

        protected override Expression VisitInvocation(InvocationExpression node)
        {
            Found = true;
            return base.VisitInvocation(node);
        }
    }

    private static readonly MethodInfo EnumerableAny = typeof(Enumerable).GetMethods()
        .Single(m => m.Name == nameof(Enumerable.Any) && m.GetParameters().Length == 2).MakeGenericMethod(typeof(Row));

    private static readonly MethodInfo QueryableAny = typeof(Queryable).GetMethods()
        .Single(m => m.Name == nameof(Queryable.Any) && m.GetParameters().Length == 2).MakeGenericMethod(typeof(Row));

    private static ISpecification<Row> Leaf(int id) => Spec.Where<Row>(r => r.Id == id);

    private static List<ISpecification<Row>> Leaves(int count) => [.. Enumerable.Range(0, count).Select(Leaf)];

    // ((id == target) ? 1 : 0) != ((... ? 1 : 0)): a right-nested Xor chain in the library's form, true when id is one
    // of target .. target + levels. Every level leaves one more value pending across the branches below it.
    private static Expression Chain(Expression id, Expression target, int levels)
    {
        Expression chain = Expression.Equal(id, Expression.Add(target, Expression.Constant(levels)));
        for (int i = levels - 1; i >= 0; i--)
            chain = Expression.NotEqual(Count(Expression.Equal(id, Expression.Add(target, Expression.Constant(i)))), Count(chain));

        return chain;
    }

    private static Expression Count(Expression test) => Expression.Condition(test, Expression.Constant(1), Expression.Constant(0));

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

    private static void ShouldAgreeWithTheInterpreter<T>(Expression<Func<T, bool>> expression, IEnumerable<T> values, int stackSize = SmallStack)
    {
        ISpecification<T> spec = Spec.Where(expression);
        Func<T, bool> interpreted = expression.Compile(preferInterpretation: true);
        Func<T, bool> compiled = spec.Compile();

        foreach (T value in values)
        {
            bool expected = interpreted(value);
            OnStack(stackSize, () => compiled(value)).ShouldBe(expected);
            OnStack(stackSize, () => spec.IsSatisfiedBy(value)).ShouldBe(expected);
        }
    }

    private static Basket BasketOf(int target, params int[] ids) => new() { Target = target, Rows = [.. ids.Select(id => new Row { Id = id })] };

    [Fact]
    public void ForNone_Over_A_Large_AtLeast_Should_Evaluate_On_A_512KB_Stack()
    {
        ISpecification<Basket> spec = Specifications.AtLeast(1, Leaves(50000)).ForNone((Basket b) => b.Rows);

        OnStack(512 * 1024, () => spec.IsSatisfiedBy(BasketOf(0, 49999))).ShouldBeFalse();
        OnStack(512 * 1024, () => spec.IsSatisfiedBy(BasketOf(0, 50000))).ShouldBeTrue();
    }

    // A lambda nested in a nested lambda: its parts take the parameters of both enclosing lambdas.
    [Fact]
    public void ForAny_Of_ForAny_Over_A_Large_AtLeast_Should_Evaluate_On_A_512KB_Stack()
    {
        ISpecification<Shop> spec = Specifications.AtLeast(1, Leaves(50000)).ForAny((Basket b) => b.Rows).ForAny((Shop s) => s.Baskets);
        Func<Shop, bool> compiled = spec.Compile();

        OnStack(512 * 1024, () => compiled(new Shop { Baskets = [BasketOf(0, -1), BasketOf(0, 49999)] })).ShouldBeTrue();
        OnStack(512 * 1024, () => spec.IsSatisfiedBy(new Shop { Baskets = [BasketOf(0, -1), BasketOf(0, 50000)] })).ShouldBeFalse();
    }

    // The pending rule applies in a nested lambda too, and its parts read the parameter of the enclosing lambda.
    [Fact]
    public void A_Nested_Right_Nested_Chain_Reading_The_Outer_Parameter_Should_Evaluate_On_A_Small_Stack()
    {
        ParameterExpression basket = Expression.Parameter(typeof(Basket), "b");
        ParameterExpression row = Expression.Parameter(typeof(Row), "r");
        Expression chain = Chain(Expression.Property(row, nameof(Row.Id)), Expression.Property(basket, nameof(Basket.Target)), 600);
        Expression<Func<Basket, bool>> expression = Expression.Lambda<Func<Basket, bool>>(
            Expression.Call(EnumerableAny, Expression.Property(basket, nameof(Basket.Rows)), Expression.Lambda<Func<Row, bool>>(chain, row)), basket);

        ShouldAgreeWithTheInterpreter(expression, [BasketOf(10, 9), BasketOf(10, 10), BasketOf(10, 300), BasketOf(10, 610), BasketOf(10, 611), BasketOf(-5, 0, 700)]);
    }

    // A nested lambda may declare the parameter of the lambda around it again; a part takes it once.
    [Fact]
    public void A_Nested_Lambda_Reusing_The_Outer_Parameter_Should_Evaluate_Correctly()
    {
        ParameterExpression row = Expression.Parameter(typeof(Row), "r");
        Expression chain = Chain(Expression.Property(row, nameof(Row.Id)), Expression.Constant(0), 30);
        Expression<Func<Row, bool>> expression = Expression.Lambda<Func<Row, bool>>(
            Expression.Call(EnumerableAny, Expression.Property(row, nameof(Row.Children)), Expression.Lambda<Func<Row, bool>>(chain, row)), row);

        ShouldAgreeWithTheInterpreter(expression,
        [
            new Row { Id = 5, Children = [new Row { Id = 40 }] },
            new Row { Id = 40, Children = [new Row { Id = 5 }] },
            new Row { Id = 5 }
        ]);
    }

    // A quoted lambda is handed to the query provider as written, however deep it is.
    [Fact]
    public void A_Quoted_Lambda_Should_Reach_The_Query_Provider_As_Written()
    {
        ParameterExpression basket = Expression.Parameter(typeof(Basket), "b");
        ParameterExpression row = Expression.Parameter(typeof(Row), "r");
        Expression<Func<Row, bool>> predicate = Expression.Lambda<Func<Row, bool>>(
            Chain(Expression.Property(row, nameof(Row.Id)), Expression.Constant(0), 30), row);
        Expression<Func<Basket, bool>> expression = Expression.Lambda<Func<Basket, bool>>(
            Expression.Call(QueryableAny, Expression.Property(basket, nameof(Basket.Query)), Expression.Quote(predicate)), basket);
        RecordingQuery query = new();

        Spec.Where(expression).Compile()(new Basket { Query = query }).ShouldBeTrue();

        MethodCallExpression call = query.Recorded.ShouldBeAssignableTo<MethodCallExpression>()!;
        Expression received = ((UnaryExpression)call.Arguments[1]).Operand;
        InvokeFinder finder = new();
        finder.Visit(received);
        finder.Found.ShouldBeFalse();
        received.ToString().ShouldBe(predicate.ToString());
    }

    // A lambda inside a block may read the block's variables, which a part could not: it stays whole.
    [Fact]
    public void A_Nested_Lambda_In_A_Block_Should_Read_The_Block_Variables()
    {
        ParameterExpression basket = Expression.Parameter(typeof(Basket), "b");
        ParameterExpression row = Expression.Parameter(typeof(Row), "r");
        ParameterExpression target = Expression.Variable(typeof(int), "t");
        Expression chain = Chain(Expression.Property(row, nameof(Row.Id)), target, 30);
        Expression body = Expression.Block([target],
            Expression.Assign(target, Expression.Property(basket, nameof(Basket.Target))),
            Expression.Call(EnumerableAny, Expression.Property(basket, nameof(Basket.Rows)), Expression.Lambda<Func<Row, bool>>(chain, row)));

        ShouldAgreeWithTheInterpreter(Expression.Lambda<Func<Basket, bool>>(body, basket), [BasketOf(10, 9), BasketOf(10, 25), BasketOf(10, 41)]);
    }

    // A lambda inside a catch may read the caught exception, which a part could not: it stays whole.
    [Fact]
    public void A_Nested_Lambda_In_A_Catch_Should_Read_The_Exception()
    {
        ParameterExpression basket = Expression.Parameter(typeof(Basket), "b");
        ParameterExpression row = Expression.Parameter(typeof(Row), "r");
        ParameterExpression exception = Expression.Variable(typeof(InvalidOperationException), "e");
        Expression length = Expression.Property(Expression.Property(exception, nameof(Exception.Message)), nameof(string.Length));
        Expression chain = Chain(Expression.Property(row, nameof(Row.Id)), length, 30);
        Expression thrown = Expression.Throw(Expression.New(
            typeof(InvalidOperationException).GetConstructor([typeof(string)])!, Expression.Constant("four")));
        Expression body = Expression.TryCatch(
            Expression.Block(thrown, Expression.Constant(false)),
            Expression.Catch(exception,
                Expression.Call(EnumerableAny, Expression.Property(basket, nameof(Basket.Rows)), Expression.Lambda<Func<Row, bool>>(chain, row))));

        // The interpreter cannot read a caught exception from a nested lambda, so the outcomes are spelled out.
        ISpecification<Basket> spec = Spec.Where(Expression.Lambda<Func<Basket, bool>>(body, basket));
        Func<Basket, bool> compiled = spec.Compile();

        foreach ((int id, bool expected) in new[] { (3, false), (4, true), (34, true), (35, false) })
        {
            OnStack(SmallStack, () => compiled(BasketOf(0, id))).ShouldBe(expected);
            OnStack(SmallStack, () => spec.IsSatisfiedBy(BasketOf(0, id))).ShouldBe(expected);
        }
    }

    // A part takes its own copy of the parameters, so a tree that assigns the parameter of a nested lambda is compiled
    // whole: the assignment deep in the chain must be seen by the comparison after it.
    [Fact]
    public void A_Nested_Lambda_Assigning_Its_Parameter_Should_Be_Compiled_Whole()
    {
        ParameterExpression basket = Expression.Parameter(typeof(Basket), "b");
        ParameterExpression row = Expression.Parameter(typeof(Row), "r");
        Expression spare = Expression.Property(basket, nameof(Basket.Spare));
        Expression chain = Expression.Equal(Expression.Assign(row, spare), spare);
        for (int i = 0; i < 30; i++)
            chain = Expression.NotEqual(Expression.Equal(Expression.Property(row, nameof(Row.Id)), Expression.Constant(-1 - i)), chain);

        Expression predicate = Expression.AndAlso(chain, Expression.Equal(Expression.Property(row, nameof(Row.Id)), Expression.Constant(2)));
        Expression<Func<Basket, bool>> expression = Expression.Lambda<Func<Basket, bool>>(
            Expression.Call(EnumerableAny, Expression.Property(basket, nameof(Basket.Rows)), Expression.Lambda<Func<Row, bool>>(predicate, row)), basket);
        Basket value = BasketOf(0, 1);
        value.Spare = new Row { Id = 2 };

        Spec.Where(expression).Compile()(value).ShouldBeTrue();
    }
}
