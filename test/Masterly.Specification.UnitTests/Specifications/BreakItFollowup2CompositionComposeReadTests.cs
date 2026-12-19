using System.Diagnostics;
using System.Linq.Expressions;
using Shouldly;

namespace Masterly.Specification.UnitTests;

/// <summary>
/// break-it follow-ups round 2, composition lane (follow-ups of FC8): And / Or read a value through a chain of casts,
/// fields or array elements with a recursive helper that had no stack guard, and walked each interface-typed sequence
/// argument for a parameter separately, so a deep nest of calls such as Concat took time quadratic in its depth.
/// </summary>
public class BreakItFollowup2CompositionComposeReadTests(ITestOutputHelper output)
{
    private sealed class Row
    {
        public int Id { get; set; }
        public List<int> Ids { get; set; } = [];
    }

    private sealed class Link
    {
        public Link? Next;
    }

    private const int Depth = 20_000;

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

    // r => Enumerable.Contains((IEnumerable<int>)(IEnumerable<int>)...ids, r.Id)
    [Fact]
    public void And_With_A_Deep_Chain_Of_Casts_On_A_512KB_Thread_Should_Not_Overflow_The_Stack()
    {
        ParameterExpression row = Expression.Parameter(typeof(Row), "r");
        Expression ids = Expression.Constant(new List<int> { 1, 2 }, typeof(IEnumerable<int>));
        for (int i = 0; i < Depth; i++)
            ids = Expression.Convert(ids, typeof(IEnumerable<int>));

        Expression<Func<Row, bool>> deep = Expression.Lambda<Func<Row, bool>>(
            Expression.Call(typeof(Enumerable), nameof(Enumerable.Contains), [typeof(int)], ids, Expression.Property(row, nameof(Row.Id))), row);
        Expression<Func<Row, bool>> first = r => r.Id >= 0;

        OnAThreadOf(512 * 1024, () => first.And(deep).Parameters[0].ShouldBeSameAs(first.Parameters[0]));
    }

    // r => ReferenceEquals(head.Next.Next...Next, r)
    [Fact]
    public void And_With_A_Deep_Chain_Of_Fields_On_A_512KB_Thread_Should_Not_Overflow_The_Stack()
    {
        Link head = new();
        for (int i = 0; i < Depth; i++)
            head = new Link { Next = head };

        ParameterExpression row = Expression.Parameter(typeof(Row), "r");
        Expression chain = Expression.Constant(head);
        for (int i = 0; i < Depth; i++)
            chain = Expression.Field(chain, nameof(Link.Next));

        Expression<Func<Row, bool>> deep = Expression.Lambda<Func<Row, bool>>(
            Expression.Call(typeof(object), nameof(ReferenceEquals), null, chain, row), row);
        Expression<Func<Row, bool>> first = r => r.Id >= 0;

        OnAThreadOf(512 * 1024, () => first.And(deep).Parameters[0].ShouldBeSameAs(first.Parameters[0]));
    }

    // r => r.Ids.Concat(ids).Concat(ids)...Contains(r.Id): every Concat's first argument is a sequence that depends on
    // the row, found only at the bottom of the nest.
    private static Expression<Func<Row, bool>> ConcatNest(int depth)
    {
        ParameterExpression row = Expression.Parameter(typeof(Row), "r");
        Expression ids = Expression.Constant(new List<int> { 1, 2 }, typeof(IEnumerable<int>));
        Expression sequence = Expression.Property(row, nameof(Row.Ids));
        for (int i = 0; i < depth; i++)
            sequence = Expression.Call(typeof(Enumerable), nameof(Enumerable.Concat), [typeof(int)], sequence, ids);

        return Expression.Lambda<Func<Row, bool>>(
            Expression.Call(typeof(Enumerable), nameof(Enumerable.Contains), [typeof(int)], sequence, Expression.Property(row, nameof(Row.Id))), row);
    }

    // The best of three runs at 5,000 and at 20,000 levels: about 5 and 18 ms when linear, about 175 ms and 2.8 s when
    // quadratic (net11.0). The ratio, rather than a wall-clock bound, keeps the test stable on a loaded machine.
    [Fact]
    public void And_With_A_Deep_Nest_Of_Concat_Should_Take_Linear_Time()
    {
        Expression<Func<Row, bool>> first = r => r.Id >= 0;
        Expression<Func<Row, bool>> shallow = ConcatNest(Depth / 4);
        Expression<Func<Row, bool>> deep = ConcatNest(Depth);
        TimeSpan quarter = TimeSpan.MaxValue;
        TimeSpan full = TimeSpan.MaxValue;

        OnAThreadOf(64 * 1024 * 1024, () =>
        {
            for (int run = 0; run < 3; run++)
            {
                Stopwatch watch = Stopwatch.StartNew();
                first.And(shallow).Parameters[0].ShouldBeSameAs(first.Parameters[0]);
                quarter = TimeSpan.FromTicks(Math.Min(quarter.Ticks, watch.Elapsed.Ticks));

                watch.Restart();
                first.And(deep).Parameters[0].ShouldBeSameAs(first.Parameters[0]);
                full = TimeSpan.FromTicks(Math.Min(full.Ticks, watch.Elapsed.Ticks));
            }
        });

        output.WriteLine($"{Depth / 4:N0} levels in {quarter.TotalMilliseconds:N1} ms, {Depth:N0} levels in {full.TotalMilliseconds:N1} ms");
        full.ShouldBeLessThan(quarter * 8);
    }
}
