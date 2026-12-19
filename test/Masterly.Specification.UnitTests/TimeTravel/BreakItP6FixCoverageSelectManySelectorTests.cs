using Shouldly;

namespace Masterly.Specification.UnitTests;

// Closes the coverage gap left by the fix for BI-6.25: a SelectMany whose selector is a delegate rather than a
// lambda keeps the selector as it is and is still applied to its unfiltered source.
public class BreakItP6FixCoverageSelectManySelectorTests
{
    private sealed class Shift
    {
        public DateTime Start { get; init; }
        public DateTime End { get; init; }
        public DateTime BreakStart { get; init; }
        public DateTime BreakEnd { get; init; }
    }

    private sealed class Room
    {
        public List<Shift> Bookings { get; init; } = [];
    }

    private sealed class Employee
    {
        public List<Room> Rooms { get; init; } = [];
    }

    [Fact]
    public void Timeline_Should_Find_The_Breaks_When_The_SelectMany_Selector_Is_A_Delegate()
    {
        Func<Room, IEnumerable<Shift>> bookings = r => r.Bookings;
        ISpecification<Employee> onBreak = Spec.Where<Employee>(e =>
            e.Rooms.Where(r => r.Bookings.Any(s => s.Start <= DateTime.UtcNow && DateTime.UtcNow < s.End)).SelectMany(bookings)
                .Any(s => s.BreakStart <= DateTime.UtcNow && DateTime.UtcNow < s.BreakEnd));
        Employee employee = new()
        {
            Rooms =
            [
                .. Enumerable.Range(1, 6).Select(day => new Room
                {
                    Bookings =
                    [
                        new Shift
                        {
                            Start = new DateTime(2026, 3, day, 9, 0, 0),
                            End = new DateTime(2026, 3, day, 17, 0, 0),
                            BreakStart = new DateTime(2026, 3, day, 12, 20, 0),
                            BreakEnd = new DateTime(2026, 3, day, 12, 35, 0)
                        }
                    ]
                })
            ]
        };

        SpecificationTimeline timeline = onBreak.Timeline(employee,
            new DateTimeOffset(2026, 3, 1, 13, 0, 0, TimeSpan.Zero), new DateTimeOffset(2026, 3, 31, 13, 0, 0, TimeSpan.Zero));

        timeline.SatisfiedDuration.ShouldBe(TimeSpan.FromMinutes(75), timeline.ToString());
    }
}
