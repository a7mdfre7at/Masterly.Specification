using Shouldly;

namespace Masterly.Specification.UnitTests;

/// <summary>
/// break-it P7 fix (BI-7.20): TimeTravelEngine no longer samples a comparison or boolean call on its own when every
/// clock read in it is inside a comparison already sampled, because it can only change when one of those does. A nest of
/// comparisons (a long Xor or Iff chain) is then one condition instead of one per level. These tests pin that a short
/// window between the inner comparisons is still found, that a comparison reading the clock outside them is still
/// sampled, and that long chains of the neighbouring shapes finish quickly.
/// </summary>
public class BreakItP7FixCoverageNestedClockComparisonTests
{
    private static readonly TimeSpan Allowed = TimeSpan.FromSeconds(60);

    private static readonly DateTimeOffset From = new(2030, 1, 1, 0, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset To = new(2031, 1, 1, 0, 0, 0, TimeSpan.Zero);
    private static readonly DateTime Opens = new(2030, 6, 1, 12, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime Closes = Opens.AddMinutes(10);

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private sealed class Row
    {
        public int Id { get; set; }
        public DateTime Start { get; set; }
        public DateTime End { get; set; }
    }

    private sealed class Basket
    {
        public List<Row> Rows { get; set; } = [];
    }

    private static void ShouldBeOpenOnlyBetween(SpecificationTimeline timeline, DateTime opens, DateTime closes)
    {
        timeline.Intervals.Count.ShouldBe(3);
        timeline.Intervals[0].IsSatisfied.ShouldBeFalse();
        timeline.Intervals[1].IsSatisfied.ShouldBeTrue();
        timeline.Intervals[1].Start.ShouldBe(new DateTimeOffset(opens.AddTicks(1)));
        timeline.Intervals[1].End.ShouldBe(new DateTimeOffset(closes.AddTicks(1)));
        timeline.Intervals[2].IsSatisfied.ShouldBeFalse();
    }

    [Fact]
    public void Timeline_Of_Two_Clock_Comparisons_Compared_With_Each_Other_Should_Find_A_Ten_Minute_Window_In_A_Year()
    {
        ISpecification<Row> spec = Spec.Where<Row>(r => (r.Start < DateTime.UtcNow) != (r.End < DateTime.UtcNow));

        ShouldBeOpenOnlyBetween(spec.Timeline(new Row { Start = Opens, End = Closes }, From, To), Opens, Closes);
    }

    [Fact]
    public void Timeline_Of_Clock_Comparisons_Passed_To_A_Boolean_Call_Should_Find_A_Ten_Minute_Window_In_A_Year()
    {
        ISpecification<Row> spec = Spec.Where<Row>(r => !Equals(r.Start < DateTime.UtcNow, r.End < DateTime.UtcNow));

        ShouldBeOpenOnlyBetween(spec.Timeline(new Row { Start = Opens, End = Closes }, From, To), Opens, Closes);
    }

    [Fact]
    public void Timeline_Of_Clock_Comparisons_Compared_Inside_A_Collection_Method_Should_Find_The_Window_Of_Each_Element()
    {
        ISpecification<Basket> spec = Spec.Where<Basket>(b => b.Rows.Any(r => (r.Start < DateTime.UtcNow) != (r.End < DateTime.UtcNow)));
        DateTime later = Opens.AddMonths(2);
        Basket basket = new() { Rows = [new Row { Start = Opens, End = Closes }, new Row { Start = later, End = later.AddMinutes(10) }] };

        SpecificationTimeline timeline = spec.Timeline(basket, From, To);

        timeline.Intervals.Count.ShouldBe(5);
        timeline.Intervals[1].Start.ShouldBe(new DateTimeOffset(Opens.AddTicks(1)));
        timeline.Intervals[1].IsSatisfied.ShouldBeTrue();
        timeline.Intervals[3].Start.ShouldBe(new DateTimeOffset(later.AddTicks(1)));
        timeline.Intervals[3].End.ShouldBe(new DateTimeOffset(later.AddMinutes(10).AddTicks(1)));
        timeline.Intervals[3].IsSatisfied.ShouldBeTrue();
    }

    // The clock is also read outside the inner comparison, so the outer comparisons are still sampled on their own.
    [Fact]
    public void Timeline_Of_A_Comparison_Reading_The_Clock_Outside_Its_Inner_Comparison_Should_Find_A_Ten_Minute_Window()
    {
        ISpecification<Row> spec = Spec.Where<Row>(r =>
            (r.Start < DateTime.UtcNow ? DateTime.UtcNow : r.Start) > r.End
            && (r.Start < DateTime.UtcNow ? DateTime.UtcNow : r.Start) <= r.End.AddMinutes(10));

        SpecificationTimeline timeline = spec.Timeline(new Row { Start = From.UtcDateTime.AddDays(1), End = Opens }, From, To);

        ShouldBeOpenOnlyBetween(timeline, Opens, Closes);
    }

    private static ISpecification<Row> Overdue() => Temporal<Row>.For(r => r.End, new FixedClock(From)).InThePast();

    private static SpecificationTimeline? TimelineWithin<TObject>(ISpecification<TObject> spec, TObject obj)
    {
        SpecificationTimeline? timeline = null;
        Thread thread = new(() => timeline = spec.Timeline(obj, From, To)) { IsBackground = true };
        thread.Start();
        thread.Join(Allowed);
        return timeline;
    }

    private static void ShouldBecomeOverdueAt(SpecificationTimeline? timeline)
    {
        timeline.ShouldNotBeNull("Timeline did not finish within " + Allowed);
        timeline.Intervals.Count.ShouldBe(2);
        timeline.Intervals[1].IsSatisfied.ShouldBeTrue();
        timeline.Intervals[1].Start.ShouldBe(new DateTimeOffset(Opens.AddTicks(1)));
    }

    [Fact]
    public void Timeline_Of_A_Xor_Chain_Of_10000_Operands_Reading_The_Clock_In_The_Last_Should_Finish_Within_A_Minute()
    {
        ISpecification<Row> spec = Spec.Where<Row>(r => r.Id == 1);
        for (int i = 2; i < 10000; i++)
            spec = spec.Xor(Spec.Where<Row>(r => r.Id == i));

        ShouldBecomeOverdueAt(TimelineWithin(spec.Xor(Overdue()), new Row { Id = -7, End = Opens }));
    }

    // Iff of operands that are all false for the row is the parity of their count: 1,999 Iffs of false operands
    // with `overdue` first is `overdue` itself when the count of the others is even.
    [Fact]
    public void Timeline_Of_An_Iff_Chain_Of_2001_Operands_Reading_The_Clock_In_The_First_Should_Finish_Within_A_Minute()
    {
        ISpecification<Row> spec = Overdue();
        for (int i = 1; i <= 2000; i++)
            spec = spec.Iff(Spec.Where<Row>(r => r.Id == i));

        ShouldBecomeOverdueAt(TimelineWithin(spec, new Row { Id = -7, End = Opens }));
    }

    [Fact]
    public void Timeline_Of_A_Xor_Chain_Of_2000_Operands_Inside_A_Collection_Method_Should_Finish_Within_A_Minute()
    {
        ISpecification<Row> chain = Overdue();
        for (int i = 1; i < 2000; i++)
            chain = chain.Xor(Spec.Where<Row>(r => r.Id == i));

        ISpecification<Basket> spec = chain.ForAny((Basket b) => b.Rows);

        ShouldBecomeOverdueAt(TimelineWithin(spec, new Basket { Rows = [new Row { Id = -7, End = Opens }] }));
    }
}
