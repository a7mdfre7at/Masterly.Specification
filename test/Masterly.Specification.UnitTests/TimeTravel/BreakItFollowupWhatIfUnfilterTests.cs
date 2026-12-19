using Shouldly;

namespace Masterly.Specification.UnitTests;

// Break-it follow-ups FW2 (BI-6.25) and FW3 (BI-6.26): unfiltering a clock-filtered collection in time travel.
public class BreakItFollowupWhatIfUnfilterTests
{
    private readonly record struct Slot(DateTime BreakStart, DateTime BreakEnd);

    private sealed class Shift
    {
        public DateTime Start { get; init; }
        public DateTime End { get; init; }
        public DateTime BreakStart { get; init; }
        public DateTime BreakEnd { get; init; }
        public Slot? Task { get; init; }
    }

    private sealed class Room
    {
        public List<Shift> Bookings { get; init; } = [];
    }

    private sealed class Employee
    {
        public List<Shift> Shifts { get; init; } = [];
        public List<Room> Rooms { get; init; } = [];
    }

    private static DateTimeOffset Utc(int month, int day, int hour = 0, int minute = 0) =>
        new(2026, month, day, hour, minute, 0, TimeSpan.Zero);

    private static readonly DateTimeOffset From = Utc(3, 1, 13);
    private static readonly DateTimeOffset To = Utc(3, 31, 13);

    // Six day shifts, 1 to 6 March, 09:00 to 17:00, each with a break from 12:20 to 12:35: from 1 March
    // 13:00, five breaks are left (75 minutes).
    private static List<Shift> SixShifts() =>
    [
        .. Enumerable.Range(1, 6).Select(day => new Shift
        {
            Start = new DateTime(2026, 3, day, 9, 0, 0),
            End = new DateTime(2026, 3, day, 17, 0, 0),
            BreakStart = new DateTime(2026, 3, day, 12, 20, 0),
            BreakEnd = new DateTime(2026, 3, day, 12, 35, 0),
            Task = new Slot(new DateTime(2026, 3, day, 12, 20, 0), new DateTime(2026, 3, day, 12, 35, 0))
        })
    ];

    [Fact]
    public void FW2_Timeline_Should_Find_The_Breaks_When_The_SelectMany_Selector_Is_Cast_To_IEnumerable()
    {
        ISpecification<Employee> onBreak = Spec.Where<Employee>(e =>
            e.Rooms.SelectMany(r => (IEnumerable<Shift>)r.Bookings.Where(s => s.Start <= DateTime.UtcNow && DateTime.UtcNow < s.End).ToList())
                .Any(s => s.BreakStart <= DateTime.UtcNow && DateTime.UtcNow < s.BreakEnd));

        SpecificationTimeline timeline = onBreak.Timeline(new Employee { Rooms = [new Room { Bookings = SixShifts() }] }, From, To);

        timeline.SatisfiedDuration.ShouldBe(TimeSpan.FromMinutes(75), timeline.ToString());
    }

    // A selector held in a delegate is opaque to the expression tree: the clock it reads is not seen, so it
    // keeps reading the real clock (long after these shifts) and no break is found. A stated limit.
    [Fact]
    public void FW2_Timeline_Does_Not_See_The_Clock_Read_By_A_SelectMany_Selector_Held_In_A_Delegate()
    {
        Func<Room, IEnumerable<Shift>> active = r => r.Bookings.Where(s => s.Start <= DateTime.UtcNow && DateTime.UtcNow < s.End);
        ISpecification<Employee> onBreak = Spec.Where<Employee>(e =>
            e.Rooms.SelectMany(active).Any(s => s.BreakStart <= DateTime.UtcNow && DateTime.UtcNow < s.BreakEnd));

        onBreak.Timeline(new Employee { Rooms = [new Room { Bookings = SixShifts() }] }, From, To).IsNeverSatisfied.ShouldBeTrue();
    }

    // The filter also guards the Select projection: the unplanned shift (no task) comes first, and reading
    // its task throws. It must add nothing, not stop the sampling of the shifts after it.
    [Fact]
    public void FW3_Timeline_Should_Find_The_Breaks_When_The_Select_Projection_Throws_On_An_Excluded_Shift()
    {
        ISpecification<Employee> onBreak = Spec.Where<Employee>(e =>
            e.Shifts.Where(s => s.Task != null && s.Start <= DateTime.UtcNow && DateTime.UtcNow < s.End).Select(s => s.Task!.Value)
                .Any(t => t.BreakStart <= DateTime.UtcNow && DateTime.UtcNow < t.BreakEnd));
        Employee employee = new() { Shifts = [new Shift { Start = new DateTime(2026, 2, 28, 9, 0, 0), End = new DateTime(2026, 2, 28, 17, 0, 0) }, .. SixShifts()] };

        SpecificationTimeline timeline = onBreak.Timeline(employee, From, To);

        timeline.SatisfiedDuration.ShouldBe(TimeSpan.FromMinutes(75), timeline.ToString());
    }

    [Fact]
    public void FW3_NextChange_Should_Be_Tomorrows_Break_When_The_Select_Projection_Throws_On_An_Excluded_Shift()
    {
        ISpecification<Employee> onBreak = Spec.Where<Employee>(e =>
            e.Shifts.Where(s => s.Task != null && s.Start <= DateTime.UtcNow && DateTime.UtcNow < s.End).Select(s => s.Task!.Value)
                .Any(t => t.BreakStart <= DateTime.UtcNow && DateTime.UtcNow < t.BreakEnd));
        Employee employee = new() { Shifts = [new Shift { Start = new DateTime(2026, 2, 28, 9, 0, 0), End = new DateTime(2026, 2, 28, 17, 0, 0) }, .. SixShifts()] };

        onBreak.NextChange(employee, TimeSpan.FromDays(30), new FixedClock(From))!.At.ShouldBe(Utc(3, 2, 12, 20));
    }

    // A source built by a call that is not peeled (List<T>.FindAll) is sampled at the two ends of the window
    // only, a stated limit: the Select over it is left as it is, and breaks are missed.
    [Fact]
    public void FW3_Timeline_Samples_Only_The_Ends_When_The_Select_Source_Is_Built_By_FindAll()
    {
        ISpecification<Employee> onBreak = Spec.Where<Employee>(e =>
            e.Shifts.FindAll(s => s.Task != null && s.Start <= DateTime.UtcNow && DateTime.UtcNow < s.End).Select(s => s.Task!.Value)
                .Any(t => t.BreakStart <= DateTime.UtcNow && DateTime.UtcNow < t.BreakEnd));

        SpecificationTimeline timeline = onBreak.Timeline(new Employee { Shifts = SixShifts() }, From, To);

        timeline.SatisfiedDuration.ShouldBeLessThan(TimeSpan.FromMinutes(75), timeline.ToString());
    }

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;

        public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;
    }
}
