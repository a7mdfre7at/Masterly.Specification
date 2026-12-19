using Shouldly;

namespace Masterly.Specification.UnitTests;

public class BreakItP6FixCoverageManyComparisonsTests
{
    private sealed class Slot
    {
        public DateTime From { get; init; }
        public DateTime To { get; init; }
    }

    private sealed class Door
    {
        public List<Slot> Slots { get; init; } = [];
    }

    [Fact]
    public void Timeline_Should_Find_Every_Opening_Of_A_Rule_With_More_Than_64_Comparisons_Inside_Collection_Methods()
    {
        // 40 rules, each with two comparisons that read the element and the clock: 80 element comparisons.
        ISpecification<Door> rule = Specifications.AnyOf(Enumerable.Range(0, 40).Select(k =>
        {
            double hours = k * 12;
            return Spec.Where<Door>(d => d.Slots.Any(s => s.From.AddHours(hours) <= DateTime.UtcNow && DateTime.UtcNow < s.To.AddHours(hours)));
        }).ToList());
        Door door = new() { Slots = [new Slot { From = new(2026, 3, 1, 10, 7, 0, DateTimeKind.Utc), To = new(2026, 3, 1, 10, 17, 0, DateTimeKind.Utc) }] };

        SpecificationTimeline timeline = rule.Timeline(door, new DateTimeOffset(2026, 3, 1, 0, 0, 0, TimeSpan.Zero), new DateTimeOffset(2026, 4, 1, 0, 0, 0, TimeSpan.Zero));

        timeline.Intervals.Count(i => i.IsSatisfied).ShouldBe(40, timeline.ToString());
    }
}
