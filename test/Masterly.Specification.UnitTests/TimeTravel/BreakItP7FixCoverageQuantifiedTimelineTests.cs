using Shouldly;

namespace Masterly.Specification.UnitTests;

/// <summary>
/// break-it P7 fix (BI-7.13): TimeTravelEngine compiles each clock-reading comparison inside the lambda of a collection
/// method as a delegate of its own. The count comparison of a large AtLeast is one of them, so it is compiled in parts
/// like the whole predicate, and probing it does not need a frame of hundreds of kilobytes.
/// </summary>
public class BreakItP7FixCoverageQuantifiedTimelineTests
{
    private const int Operands = 50000;

    private static readonly DateTimeOffset From = new(2029, 12, 1, 0, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset To = new(2030, 2, 1, 0, 0, 0, TimeSpan.Zero);

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private sealed class Row
    {
        public int Id { get; set; }
        public DateTime Due { get; set; }
    }

    private sealed class Basket
    {
        public List<Row> Rows { get; set; } = [];
    }

    [Fact]
    public void Timeline_Of_ForAny_Over_A_Clocked_AtLeast_Of_50000_Operands_Should_Not_Overflow_A_512KB_Stack()
    {
        // AtLeast(1, overdue, r.Id == 1, ...): for a row whose Id matches no operand, the outcome is that of `overdue`.
        List<ISpecification<Row>> operands = [Temporal<Row>.For(r => r.Due, new FixedClock(From)).InThePast()];
        operands.AddRange(Enumerable.Range(1, Operands - 1).Select(id => Spec.Where<Row>(r => r.Id == id)));
        ISpecification<Basket> spec = Specifications.AtLeast(1, operands).ForAny((Basket b) => b.Rows);
        Basket basket = new() { Rows = [new Row { Id = -7, Due = new DateTime(2030, 1, 1, 0, 0, 0, DateTimeKind.Utc) }] };

        SpecificationTimeline timeline = null!;
        Thread thread = new(() => timeline = spec.Timeline(basket, From, To), 512 * 1024);
        thread.Start();
        thread.Join();

        timeline.Intervals.Count.ShouldBe(2);
        timeline.Intervals[0].IsSatisfied.ShouldBeFalse();
        timeline.Intervals[1].IsSatisfied.ShouldBeTrue();
    }
}
