using Shouldly;

namespace Masterly.Specification.UnitTests;

/// <summary>
/// break-it P7 (compile-and-engines): a Xor chain longer than a few dozen operands is a nest of
/// <c>(A ? 1 : 0) != (B ? 1 : 0)</c> comparisons. TimeTravelEngine's ConditionCollector treats every comparison that
/// reads a clock as a condition of its own, so when the first operand of the chain reads the clock, every level of
/// the nest (each one containing all the levels below it) is compiled as a delegate of its own and probed at every
/// sample: n delegates of up to n operands each. The time grows with the square of the length: about 1 s for 125
/// operands, 12 s for 500, 50 s for 1,000 and several minutes for 2,000, where the same chain evaluates in
/// milliseconds.
/// </summary>
public class BreakItP7XorChainTimelineTests
{
    private static readonly TimeSpan Allowed = TimeSpan.FromSeconds(60);

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private sealed class Row
    {
        public int Id { get; set; }
        public DateTime Due { get; set; }
    }

    private static readonly DateTimeOffset From = new(2029, 12, 1, 0, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset To = new(2030, 2, 1, 0, 0, 0, TimeSpan.Zero);

    private static ISpecification<Row> Leaf(int id) => Spec.Where<Row>(r => r.Id == id);

    private static ISpecification<Row> Overdue() => Temporal<Row>.For(r => r.Due, new FixedClock(From)).InThePast();

    // overdue.Xor(a1).Xor(a2)...: for a row whose Id matches no operand, the outcome is that of `overdue`.
    private static ISpecification<Row> XorChain(int operands)
    {
        ISpecification<Row> spec = Overdue();
        for (int i = 1; i < operands; i++)
            spec = spec.Xor(Leaf(i));

        return spec;
    }

    private static SpecificationTimeline? TimelineWithin(ISpecification<Row> spec, TimeSpan allowed)
    {
        SpecificationTimeline? timeline = null;
        Thread thread = new(() => timeline = spec.Timeline(new Row { Id = -7, Due = new DateTime(2030, 1, 1, 0, 0, 0, DateTimeKind.Utc) }, From, To))
        {
            IsBackground = true
        };
        thread.Start();
        thread.Join(allowed);
        return timeline;
    }

    [Fact]
    public void Timeline_Of_A_Xor_Chain_Of_2000_Operands_Should_Finish_Within_A_Minute()
    {
        SpecificationTimeline? timeline = TimelineWithin(XorChain(2000), Allowed);

        timeline.ShouldNotBeNull("Timeline did not finish within " + Allowed);
        timeline.Intervals.Count.ShouldBe(2);
    }

    // Control: the same chain is evaluated in well under a second.
    [Fact]
    public void Control_A_Xor_Chain_Of_2000_Operands_Evaluates_Quickly()
    {
        Func<Row, bool> compiled = XorChain(2000).Compile();

        compiled(new Row { Id = -7, Due = new DateTime(2020, 1, 1, 0, 0, 0, DateTimeKind.Utc) }).ShouldBeTrue();
        compiled(new Row { Id = 5, Due = new DateTime(2020, 1, 1, 0, 0, 0, DateTimeKind.Utc) }).ShouldBeFalse();
    }

    // Control: a short chain gives the one change, when the row becomes overdue.
    [Fact]
    public void Control_Timeline_Of_A_Xor_Chain_Of_50_Operands_Finds_The_Change()
    {
        SpecificationTimeline? timeline = TimelineWithin(XorChain(50), Allowed);

        timeline.ShouldNotBeNull();
        timeline.Intervals.Count.ShouldBe(2);
        timeline.Intervals[0].IsSatisfied.ShouldBeFalse();
        timeline.Intervals[1].IsSatisfied.ShouldBeTrue();
    }

    // Control: an And chain of the same length, whose comparisons do not nest, finishes in time.
    [Fact]
    public void Control_Timeline_Of_An_And_Chain_Of_2000_Operands_Finishes()
    {
        ISpecification<Row> spec = Overdue();
        for (int i = 1; i < 2000; i++)
            spec = spec.And(Leaf(i).Not());

        TimelineWithin(spec, Allowed).ShouldNotBeNull();
    }
}
