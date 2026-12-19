using System.Linq.Expressions;
using Shouldly;

namespace Masterly.Specification.UnitTests;

// Break-it pass 5, area what-if-p4-fixes: proofs for time travel. Each test states the expected behaviour;
// a failing test is a defect, a test named Control passes and shows the neighbouring case that works.
public class BreakItP5TimeTravelTests
{
    private sealed class Shift
    {
        public string Name { get; init; } = "";
        public DateTime Start { get; init; }
        public DateTime End { get; init; }
        public DateTime BreakStart { get; init; }
        public DateTime BreakEnd { get; init; }
        public List<Shift> Parts { get; init; } = [];

        public override string ToString() => Name;
    }

    // A value-type element that is equal to another when its identifier is.
    private struct Stay
    {
        public int Id { get; init; }
        public DateTime From { get; init; }
        public DateTime Until { get; init; }

        public override readonly bool Equals(object? obj) => obj is Stay other && other.Id == Id;

        public override readonly int GetHashCode() => Id;
    }

    private sealed class Employee
    {
        public List<Shift> Shifts { get; init; } = [];
        public List<Shift> Fixed { get; init; } = [];
        public List<Shift> Night { get; init; } = [];
        public Shift? Standby { get; init; }
        public List<Stay> Stays { get; init; } = [];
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

    // ---- A: one predicate lambda used with two clock-filtered collections ----

    private static readonly Expression<Func<Shift, bool>> BreakNow =
        s => s.BreakStart <= DateTime.UtcNow && DateTime.UtcNow < s.BreakEnd;

    private static ISpecification<Employee> DayBreak() => Property<Employee>
        .For(e => e.Shifts.Where(s => s.Start <= DateTime.UtcNow && DateTime.UtcNow < s.End)).Any(BreakNow);

    private static ISpecification<Employee> NightBreak() => Property<Employee>
        .For(e => e.Night.Where(s => s.Start <= DateTime.UtcNow && DateTime.UtcNow < s.End)).Any(BreakNow);

    [Fact]
    public void A1_Control_The_Day_Rule_Alone_Finds_The_Five_Breaks()
    {
        Employee employee = new() { Shifts = SixShifts() };

        DayBreak().Timeline(employee, From, To).SatisfiedDuration.ShouldBe(TimeSpan.FromMinutes(75));
        DayBreak().NextChange(employee, TimeSpan.FromDays(30), new FixedClock(From))!.At.ShouldBe(Utc(2026, 3, 2, 12, 20));
    }

    [Fact]
    public void A1_Timeline_Should_Find_The_Same_Breaks_When_The_Predicate_Is_Shared_With_A_Second_Collection()
    {
        ISpecification<Employee> either = DayBreak().Or(NightBreak());
        Employee employee = new() { Shifts = SixShifts() };

        either.AsOf(Utc(2026, 3, 2, 12, 25)).IsSatisfiedBy(employee).ShouldBeTrue();
        either.AsOf(Utc(2026, 3, 4, 12, 25)).IsSatisfiedBy(employee).ShouldBeTrue();

        SpecificationTimeline timeline = either.Timeline(employee, From, To);

        timeline.SatisfiedDuration.ShouldBe(TimeSpan.FromMinutes(75), timeline.ToString());
    }

    [Fact]
    public void A2_NextChange_Should_Be_Tomorrows_Break_When_The_Predicate_Is_Shared_With_A_Second_Collection()
    {
        Employee employee = new() { Shifts = SixShifts() };

        TimeChange? change = DayBreak().Or(NightBreak()).NextChange(employee, TimeSpan.FromDays(30), new FixedClock(From));

        change.ShouldNotBeNull();
        change.At.ShouldBe(Utc(2026, 3, 2, 12, 20), "the next break starts on 2 March at 12:20");
    }

    [Fact]
    public void A3_Control_The_Same_Rule_With_A_Predicate_Of_Its_Own_Per_Collection_Finds_The_Five_Breaks()
    {
        ISpecification<Employee> day = Property<Employee>
            .For(e => e.Shifts.Where(s => s.Start <= DateTime.UtcNow && DateTime.UtcNow < s.End))
            .Any(s => s.BreakStart <= DateTime.UtcNow && DateTime.UtcNow < s.BreakEnd);
        ISpecification<Employee> night = Property<Employee>
            .For(e => e.Night.Where(s => s.Start <= DateTime.UtcNow && DateTime.UtcNow < s.End))
            .Any(s => s.BreakStart <= DateTime.UtcNow && DateTime.UtcNow < s.BreakEnd);

        day.Or(night).Timeline(new Employee { Shifts = SixShifts() }, From, To).SatisfiedDuration.ShouldBe(TimeSpan.FromMinutes(75));
    }

    // ---- B: Enumerable calls that keep the element type but are not a filter of their first argument ----

    [Fact]
    public void B1_Control_A_Clock_Filtered_Collection_Followed_By_Concat_Finds_The_Five_Breaks()
    {
        ISpecification<Employee> onBreak = Spec.Where<Employee>(e =>
            e.Shifts.Where(s => s.Start <= DateTime.UtcNow && DateTime.UtcNow < s.End).Concat(e.Fixed)
                .Any(s => s.BreakStart <= DateTime.UtcNow && DateTime.UtcNow < s.BreakEnd));

        onBreak.Timeline(new Employee { Shifts = SixShifts() }, From, To).SatisfiedDuration.ShouldBe(TimeSpan.FromMinutes(75));
    }

    [Fact]
    public void B1_Timeline_Should_Find_The_Breaks_When_The_Clock_Filtered_Collection_Is_Concatenated_To_Another()
    {
        ISpecification<Employee> onBreak = Spec.Where<Employee>(e =>
            e.Fixed.Concat(e.Shifts.Where(s => s.Start <= DateTime.UtcNow && DateTime.UtcNow < s.End))
                .Any(s => s.BreakStart <= DateTime.UtcNow && DateTime.UtcNow < s.BreakEnd));
        Employee employee = new() { Shifts = SixShifts() };

        onBreak.AsOf(Utc(2026, 3, 2, 12, 25)).IsSatisfiedBy(employee).ShouldBeTrue();

        SpecificationTimeline timeline = onBreak.Timeline(employee, From, To);

        timeline.SatisfiedDuration.ShouldBe(TimeSpan.FromMinutes(75), timeline.ToString());
    }

    [Fact]
    public void B2_NextChange_Should_Be_Tomorrows_Break_When_The_Clock_Filtered_Collection_Is_Concatenated_To_Another()
    {
        ISpecification<Employee> onBreak = Spec.Where<Employee>(e =>
            e.Fixed.Concat(e.Shifts.Where(s => s.Start <= DateTime.UtcNow && DateTime.UtcNow < s.End))
                .Any(s => s.BreakStart <= DateTime.UtcNow && DateTime.UtcNow < s.BreakEnd));

        TimeChange? change = onBreak.NextChange(new Employee { Shifts = SixShifts() }, TimeSpan.FromDays(30), new FixedClock(From));

        change.ShouldNotBeNull();
        change.At.ShouldBe(Utc(2026, 3, 2, 12, 20), "the next break starts on 2 March at 12:20");
    }

    [Fact]
    public void B3_Timeline_Should_Find_The_Breaks_In_A_Union_Of_Two_Clock_Filtered_Collections()
    {
        ISpecification<Employee> onBreak = Spec.Where<Employee>(e =>
            e.Night.Where(s => s.Start <= DateTime.UtcNow && DateTime.UtcNow < s.End)
                .Union(e.Shifts.Where(s => s.Start <= DateTime.UtcNow && DateTime.UtcNow < s.End))
                .Any(s => s.BreakStart <= DateTime.UtcNow && DateTime.UtcNow < s.BreakEnd));

        SpecificationTimeline timeline = onBreak.Timeline(new Employee { Shifts = SixShifts() }, From, To);

        timeline.SatisfiedDuration.ShouldBe(TimeSpan.FromMinutes(75), timeline.ToString());
    }

    [Fact]
    public void B4_Timeline_Should_Find_The_Break_Of_The_Default_Element_Of_A_Clock_Filtered_Collection()
    {
        // Nobody on shift from 2 to 20 March: the standby shift counts, and its break is on 3 March at 20:05.
        ISpecification<Employee> onBreak = Spec.Where<Employee>(e =>
            e.Shifts.Where(s => s.Start <= DateTime.UtcNow && DateTime.UtcNow < s.End).DefaultIfEmpty(e.Standby!)
                .Any(s => s.BreakStart <= DateTime.UtcNow && DateTime.UtcNow < s.BreakEnd));
        Employee employee = new()
        {
            Shifts =
            [
                new Shift { Name = "long1", Start = new DateTime(2026, 3, 1), End = new DateTime(2026, 3, 2) },
                new Shift { Name = "long2", Start = new DateTime(2026, 3, 20), End = new DateTime(2026, 4, 20) }
            ],
            Standby = new Shift { Name = "standby", BreakStart = new DateTime(2026, 3, 3, 20, 5, 0), BreakEnd = new DateTime(2026, 3, 3, 20, 15, 0) }
        };

        onBreak.AsOf(Utc(2026, 3, 3, 20, 10)).IsSatisfiedBy(employee).ShouldBeTrue();

        SpecificationTimeline timeline = onBreak.Timeline(employee, From, To);

        timeline.SatisfiedDuration.ShouldBe(TimeSpan.FromMinutes(10), timeline.ToString());
    }

    [Fact]
    public void B5_Timeline_Should_Find_The_Breaks_Of_The_Parts_Of_The_Shifts_That_Start_Inside_The_Window()
    {
        // SelectMany from Shift to Shift keeps the element type, but its elements are not those of e.Shifts.
        ISpecification<Employee> onBreak = Spec.Where<Employee>(e =>
            e.Shifts.Where(s => s.Start <= DateTime.UtcNow && DateTime.UtcNow < s.End).SelectMany(s => s.Parts)
                .Any(p => p.BreakStart <= DateTime.UtcNow && DateTime.UtcNow < p.BreakEnd));
        Employee employee = new()
        {
            Shifts =
            [
                .. SixShifts().Select(s => new Shift
                {
                    Name = s.Name, Start = s.Start, End = s.End,
                    Parts = [new Shift { Name = s.Name + ".part", BreakStart = s.BreakStart, BreakEnd = s.BreakEnd }]
                })
            ]
        };

        onBreak.AsOf(Utc(2026, 3, 2, 12, 25)).IsSatisfiedBy(employee).ShouldBeTrue();

        SpecificationTimeline timeline = onBreak.Timeline(employee, From, To);

        timeline.SatisfiedDuration.ShouldBe(TimeSpan.FromMinutes(75), timeline.ToString());
    }

    // ---- C: value-type elements that are equal by their own Equals ----

    [Fact]
    public void C1_Control_The_Same_Stays_With_Different_Identifiers_Are_Found()
    {
        ISpecification<Employee> staying = Spec.Where<Employee>(p => p.Stays.Any(v => v.From <= DateTime.UtcNow && DateTime.UtcNow < v.Until));
        Employee employee = new()
        {
            Stays =
            [
                new Stay { Id = 1, From = new DateTime(2020, 1, 1), Until = new DateTime(2020, 1, 2) },
                new Stay { Id = 2, From = new DateTime(2026, 3, 10, 10, 5, 0), Until = new DateTime(2026, 3, 10, 10, 15, 0) }
            ]
        };

        staying.Timeline(employee, Utc(2026, 1, 1), Utc(2027, 1, 1)).SatisfiedDuration.ShouldBe(TimeSpan.FromMinutes(10));
    }
}
