using System.Diagnostics;
using System.Linq.Expressions;
using Shouldly;

namespace Masterly.Specification.UnitTests;

/// <summary>
/// break-it follow-ups round 2, composition lane: when the first operand of And / Or is a merged lambda, the second is
/// walked reading the values it holds, and each level of a chain of fields read the whole chain below it again, so a
/// chain thousands of levels deep took time quadratic in its depth.
/// </summary>
public class BreakItFollowup2CompositionComposeFieldChainTests(ITestOutputHelper output)
{
    private sealed class Row
    {
        public int Id { get; set; }
    }

    private sealed class Link
    {
        public Link? Next;
    }

    // r => ReferenceEquals(head.Next.Next...Next, r)
    private static Expression<Func<Row, bool>> FieldChain(int depth)
    {
        Link head = new();
        for (int i = 0; i < depth; i++)
            head = new Link { Next = head };

        ParameterExpression row = Expression.Parameter(typeof(Row), "r");
        Expression chain = Expression.Constant(head);
        for (int i = 0; i < depth; i++)
            chain = Expression.Field(chain, nameof(Link.Next));

        return Expression.Lambda<Func<Row, bool>>(Expression.Call(typeof(object), nameof(ReferenceEquals), null, chain, row), row);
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

    // The best of three runs at 2,000 and at 8,000 levels: about 4x apart when linear, about 16x when quadratic.
    [Fact]
    public void And_Of_A_Merged_Lambda_With_A_Deep_Chain_Of_Fields_Should_Take_Linear_Time()
    {
        IQueryable<int> ids = new[] { 1 }.AsQueryable();
        Expression<Func<Row, bool>> merged = ((Expression<Func<Row, bool>>)(r => r.Id >= 0)).And(r => ids.Any());
        Expression<Func<Row, bool>> shallow = FieldChain(2_000);
        Expression<Func<Row, bool>> deep = FieldChain(8_000);
        TimeSpan quarter = TimeSpan.MaxValue;
        TimeSpan full = TimeSpan.MaxValue;

        OnAThreadOf(64 * 1024 * 1024, () =>
        {
            for (int run = 0; run < 3; run++)
            {
                Stopwatch watch = Stopwatch.StartNew();
                merged.And(shallow).Parameters[0].ShouldBeSameAs(merged.Parameters[0]);
                quarter = TimeSpan.FromTicks(Math.Min(quarter.Ticks, watch.Elapsed.Ticks));

                watch.Restart();
                merged.And(deep).Parameters[0].ShouldBeSameAs(merged.Parameters[0]);
                full = TimeSpan.FromTicks(Math.Min(full.Ticks, watch.Elapsed.Ticks));
            }
        });

        output.WriteLine($"2,000 levels in {quarter.TotalMilliseconds:N1} ms, 8,000 levels in {full.TotalMilliseconds:N1} ms");
        full.ShouldBeLessThan(quarter * 8);
    }
}
