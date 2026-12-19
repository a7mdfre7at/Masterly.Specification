using System.Linq.Expressions;
using Shouldly;

namespace Masterly.Specification.UnitTests;

// Break-it pass 6, area what-if-p5-fixes: proofs for time travel. A failing test is a defect; a test named
// Control passes and shows the neighbouring case that works.
public class BreakItP6TimeTravelTests
{
    private class Shift
    {
        public string Name { get; init; } = "";
        public DateTime Start { get; init; }
        public DateTime End { get; init; }
        public DateTime BreakStart { get; init; }
        public DateTime BreakEnd { get; init; }
        public List<Shift> Parts { get; init; } = [];
        public List<Shift>? Tasks { get; init; }

        public override string ToString() => Name;
    }

    private sealed class Room
    {
        public List<Shift> Bookings { get; init; } = [];
    }

    private sealed class Employee
    {
        public List<Shift> Shifts { get; init; } = [];
        public List<Shift> Fixed { get; init; } = [];
        public List<Room> Rooms { get; init; } = [];
    }

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;

        public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;
    }

    private static DateTimeOffset Utc(int year, int month, int day, int hour = 0, int minute = 0) =>
        new(year, month, day, hour, minute, 0, TimeSpan.Zero);

    private static readonly DateTimeOffset From = Utc(2026, 3, 1, 13);
    private static readonly DateTimeOffset To = Utc(2026, 3, 31, 13);

    // Six day shifts, 1 to 6 March, 09:00 to 17:00, each with a break from 12:20 to 12:35.
    // From 1 March 13:00 five breaks are left (2 to 6 March): 75 minutes, the next one on 2 March at 12:20.
    private static List<Shift> SixShifts() =>
    [
        .. Enumerable.Range(1, 6).Select(day => new Shift
        {
            Name = "march" + day,
            Start = new DateTime(2026, 3, day, 9, 0, 0),
            End = new DateTime(2026, 3, day, 17, 0, 0),
            BreakStart = new DateTime(2026, 3, day, 12, 20, 0),
            BreakEnd = new DateTime(2026, 3, day, 12, 35, 0)
        })
    ];

    [Fact]
    public void A0_Control_A_Clock_Filtered_Collection_Followed_By_ToList_Finds_The_Five_Breaks()
    {
        ISpecification<Employee> onBreak = Spec.Where<Employee>(e =>
            e.Shifts.Where(s => s.Start <= DateTime.UtcNow && DateTime.UtcNow < s.End).ToList()
                .Any(s => s.BreakStart <= DateTime.UtcNow && DateTime.UtcNow < s.BreakEnd));

        onBreak.Timeline(new Employee { Shifts = SixShifts() }, From, To).SatisfiedDuration.ShouldBe(TimeSpan.FromMinutes(75));
    }

    // ---- B: the clock is read inside the collection selector of SelectMany ----

    [Fact]
    public void B0_Control_A_Nested_Any_Over_The_Clock_Filtered_Bookings_Finds_The_Five_Breaks()
    {
        ISpecification<Employee> onBreak = Spec.Where<Employee>(e =>
            e.Rooms.Any(r => r.Bookings.Where(s => s.Start <= DateTime.UtcNow && DateTime.UtcNow < s.End)
                .Any(s => s.BreakStart <= DateTime.UtcNow && DateTime.UtcNow < s.BreakEnd)));

        onBreak.Timeline(new Employee { Rooms = [new Room { Bookings = SixShifts() }] }, From, To).SatisfiedDuration.ShouldBe(TimeSpan.FromMinutes(75));
    }

    [Fact]
    public void B1_Timeline_Should_Find_The_Breaks_When_SelectMany_Filters_By_The_Clock_In_Its_Selector()
    {
        ISpecification<Employee> onBreak = Spec.Where<Employee>(e =>
            e.Rooms.SelectMany(r => r.Bookings.Where(s => s.Start <= DateTime.UtcNow && DateTime.UtcNow < s.End))
                .Any(s => s.BreakStart <= DateTime.UtcNow && DateTime.UtcNow < s.BreakEnd));
        Employee employee = new() { Rooms = [new Room { Bookings = SixShifts() }] };

        onBreak.AsOf(Utc(2026, 3, 2, 12, 25)).IsSatisfiedBy(employee).ShouldBeTrue();

        SpecificationTimeline timeline = onBreak.Timeline(employee, From, To);

        timeline.SatisfiedDuration.ShouldBe(TimeSpan.FromMinutes(75), timeline.ToString());
    }

    [Fact]
    public void B2_NextChange_Should_Be_Tomorrows_Break_When_SelectMany_Filters_By_The_Clock_In_Its_Selector()
    {
        ISpecification<Employee> onBreak = Spec.Where<Employee>(e =>
            e.Rooms.SelectMany(r => r.Bookings.Where(s => s.Start <= DateTime.UtcNow && DateTime.UtcNow < s.End))
                .Any(s => s.BreakStart <= DateTime.UtcNow && DateTime.UtcNow < s.BreakEnd));

        TimeChange? change = onBreak.NextChange(new Employee { Rooms = [new Room { Bookings = SixShifts() }] }, TimeSpan.FromDays(30), new FixedClock(From));

        change.ShouldNotBeNull();
        change.At.ShouldBe(Utc(2026, 3, 2, 12, 20));
    }

    // ---- C: SelectMany over a clock-filtered collection whose filter also guards the selector ----

    private static Employee WithTasks(bool unplannedFirst)
    {
        List<Shift> shifts =
        [
            .. SixShifts().Select(s => new Shift
            {
                Name = s.Name, Start = s.Start, End = s.End,
                Tasks = [new Shift { Name = s.Name + ".task", BreakStart = s.BreakStart, BreakEnd = s.BreakEnd }]
            })
        ];
        Shift unplanned = new() { Name = "unplanned", Start = new DateTime(2026, 2, 1), End = new DateTime(2026, 2, 2), Tasks = null };
        shifts.Insert(unplannedFirst ? 0 : shifts.Count, unplanned);
        return new Employee { Shifts = shifts };
    }

    private static readonly ISpecification<Employee> TaskBreak = Spec.Where<Employee>(e =>
        e.Shifts.Where(s => s.Tasks != null && s.Start <= DateTime.UtcNow && DateTime.UtcNow < s.End).SelectMany(s => s.Tasks!)
            .Any(t => t.BreakStart <= DateTime.UtcNow && DateTime.UtcNow < t.BreakEnd));

    [Fact]
    public void C0_Control_The_Breaks_Are_Found_When_The_Shift_Without_Tasks_Comes_Last()
    {
        TaskBreak.Timeline(WithTasks(unplannedFirst: false), From, To).SatisfiedDuration.ShouldBe(TimeSpan.FromMinutes(75));
    }

    [Fact]
    public void C1_Timeline_Should_Find_The_Breaks_When_A_Shift_The_Filter_Excludes_Has_No_Tasks()
    {
        Employee employee = WithTasks(unplannedFirst: true);

        TaskBreak.AsOf(Utc(2026, 3, 2, 12, 25)).IsSatisfiedBy(employee).ShouldBeTrue();

        SpecificationTimeline timeline = TaskBreak.Timeline(employee, From, To);

        timeline.SatisfiedDuration.ShouldBe(TimeSpan.FromMinutes(75), timeline.ToString());
    }

    // ---- D: more than 64 clock-reading comparisons in the rule itself ----

    private sealed class Door
    {
        public bool Enabled { get; init; } = true;
    }

    // One ten-minute opening a day, from 10:07 to 10:17, on the first `days` days of March.
    private static ISpecification<Door> Openings(int days) => Specifications.AnyOf(Enumerable.Range(1, days).Select(day =>
    {
        DateTime from = new(2026, 3, day, 10, 7, 0, DateTimeKind.Utc);
        DateTime to = new(2026, 3, day, 10, 17, 0, DateTimeKind.Utc);
        return Spec.Where<Door>(d => d.Enabled && from <= DateTime.UtcNow && DateTime.UtcNow < to);
    }).ToList());

    [Fact]
    public void D0_Control_Thirty_Two_Openings_Are_All_Found()
    {
        SpecificationTimeline timeline = Openings(31).Timeline(new Door(), Utc(2026, 3, 1), Utc(2026, 4, 1));

        timeline.Intervals.Count(i => i.IsSatisfied).ShouldBe(31);
    }

    [Fact]
    public void D1_Timeline_Should_Find_Every_Opening_Of_A_Rule_With_Forty_Of_Them()
    {
        // Two openings a day on 20 days: 40 openings, 80 comparisons that read the clock.
        ISpecification<Door> rule = Specifications.AnyOf(Enumerable.Range(1, 20).SelectMany(day => new[] { 10, 15 }.Select(hour =>
        {
            DateTime from = new(2026, 3, day, hour, 7, 0, DateTimeKind.Utc);
            DateTime to = new(2026, 3, day, hour, 17, 0, DateTimeKind.Utc);
            return Spec.Where<Door>(d => d.Enabled && from <= DateTime.UtcNow && DateTime.UtcNow < to);
        })).ToList());
        Door door = new();

        rule.AsOf(Utc(2026, 3, 20, 15, 10)).IsSatisfiedBy(door).ShouldBeTrue();

        SpecificationTimeline timeline = rule.Timeline(door, Utc(2026, 3, 1), Utc(2026, 4, 1));

        timeline.Intervals.Count(i => i.IsSatisfied).ShouldBe(40, timeline.ToString());
    }

    [Fact]
    public void D2_NextChange_Should_Find_The_Opening_Behind_The_Sixty_Fourth_Comparison()
    {
        ISpecification<Door> rule = Specifications.AnyOf(Enumerable.Range(1, 20).SelectMany(day => new[] { 10, 15 }.Select(hour =>
        {
            DateTime from = new(2026, 3, day, hour, 7, 0, DateTimeKind.Utc);
            DateTime to = new(2026, 3, day, hour, 17, 0, DateTimeKind.Utc);
            return Spec.Where<Door>(d => d.Enabled && from <= DateTime.UtcNow && DateTime.UtcNow < to);
        })).ToList());

        TimeChange? change = rule.NextChange(new Door(), TimeSpan.FromDays(13), new FixedClock(Utc(2026, 3, 18)));

        change.ShouldNotBeNull("the door opens on 18 March at 10:07");
        change.At.ShouldBe(Utc(2026, 3, 18, 10, 7));
    }
}
