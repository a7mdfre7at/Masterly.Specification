using System.Linq.Expressions;
using Shouldly;

namespace Masterly.Specification.UnitTests;

public class BreakItP6FixCoverageDeepTimelineTests
{
    private sealed class Row
    {
        public int Id { get; set; }
    }

    [Fact]
    public void Timeline_Should_Inspect_A_Deep_Boolean_Call_On_A_Small_Stack()
    {
        // true.Equals(r.Id == 0 || r.Id == 1 || ...): the whole chain is inspected as one boolean call.
        Expression<Func<Row, bool>> chain = Specifications.AnyOf(Enumerable.Range(0, 20_000).Select(id => Spec.Where<Row>(r => r.Id == id)).ToList()).ToExpression();
        Expression<Func<Row, bool>> expression = Expression.Lambda<Func<Row, bool>>(
            Expression.Call(Expression.Constant(true), typeof(bool).GetMethod(nameof(bool.Equals), [typeof(bool)])!, chain.Body), chain.Parameters);
        DateTimeOffset from = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

        SpecificationTimeline timeline = null!;
        Thread thread = new(() => timeline = Spec.Where(expression).Timeline(new Row { Id = 1 }, from, from.AddDays(1)), 1024 * 1024);
        thread.Start();
        thread.Join();

        timeline.IsAlwaysSatisfied.ShouldBeTrue();
    }
}
