using Shouldly;

namespace Masterly.Specification.UnitTests;

// The ways a clock-filtered collection is peeled back to the collection it is built from (BI-5.26).
public class BreakItP5FixCoveragePeelingTests
{
    private sealed class Shift
    {
        public DateTime Start { get; init; }
        public DateTime End { get; init; }
        public DateTime BreakStart { get; init; }
        public DateTime BreakEnd { get; init; }
        public List<Shift> Parts { get; init; } = [];
    }

    private sealed class Employee
    {
        public List<Shift> Shifts { get; init; } = [];
        public Shift? Standby { get; init; }
    }

    private static readonly DateTimeOffset From = new(2026, 3, 1, 13, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset To = new(2026, 3, 31, 13, 0, 0, TimeSpan.Zero);

    // Six day shifts, 1 to 6 March, each with a 15-minute break: five breaks (75 minutes) are left after From.
    private static List<Shift> SixShifts() =>
    [
        .. Enumerable.Range(1, 6).Select(day => new Shift
        {
            Start = new DateTime(2026, 3, day, 9, 0, 0),
            End = new DateTime(2026, 3, day, 17, 0, 0),
            BreakStart = new DateTime(2026, 3, day, 12, 20, 0),
            BreakEnd = new DateTime(2026, 3, day, 12, 35, 0),
            Parts = [new Shift { BreakStart = new DateTime(2026, 3, day, 12, 20, 0), BreakEnd = new DateTime(2026, 3, day, 12, 35, 0) }]
        })
    ];

    [Fact]
    public void Timeline_Should_Find_The_Breaks_Through_DefaultIfEmpty_Without_A_Default_Value()
    {
        ISpecification<Employee> onBreak = Spec.Where<Employee>(e =>
            e.Shifts.Where(s => s.Start <= DateTime.UtcNow && DateTime.UtcNow < s.End).DefaultIfEmpty()
                .Any(s => s!.BreakStart <= DateTime.UtcNow && DateTime.UtcNow < s.BreakEnd));

        onBreak.Timeline(new Employee { Shifts = SixShifts() }, From, To).SatisfiedDuration.ShouldBe(TimeSpan.FromMinutes(75));
    }

    [Fact]
    public void Timeline_Should_Find_The_Breaks_Through_Prepend_And_Ordering()
    {
        ISpecification<Employee> onBreak = Spec.Where<Employee>(e =>
            e.Shifts.Where(s => s.Start <= DateTime.UtcNow && DateTime.UtcNow < s.End).OrderBy(s => s.Start).Take(3).Prepend(e.Standby!)
                .Any(s => s.BreakStart <= DateTime.UtcNow && DateTime.UtcNow < s.BreakEnd));
        Employee employee = new()
        {
            Shifts = SixShifts(),
            Standby = new Shift { BreakStart = new DateTime(2026, 3, 10, 20, 5, 0), BreakEnd = new DateTime(2026, 3, 10, 20, 15, 0) }
        };

        onBreak.Timeline(employee, From, To).SatisfiedDuration.ShouldBe(TimeSpan.FromMinutes(85));
    }

    [Fact]
    public void Timeline_Should_Find_The_Breaks_Of_A_Projection_Of_A_Clock_Filtered_Collection()
    {
        ISpecification<Employee> onBreak = Spec.Where<Employee>(e =>
            e.Shifts.Where(s => s.Start <= DateTime.UtcNow && DateTime.UtcNow < s.End).Select(s => s.Parts[0])
                .Any(p => p.BreakStart <= DateTime.UtcNow && DateTime.UtcNow < p.BreakEnd));

        onBreak.Timeline(new Employee { Shifts = SixShifts() }, From, To).SatisfiedDuration.ShouldBe(TimeSpan.FromMinutes(75));
    }

    [Fact]
    public void Timeline_Should_Sample_A_Collection_Built_By_Another_Call_At_Both_Ends()
    {
        // Cast is not peeled: the shift is in progress all month, so the ends of the window find it.
        ISpecification<Employee> onBreak = Spec.Where<Employee>(e =>
            e.Shifts.Where(s => s.Start <= DateTime.UtcNow && DateTime.UtcNow < s.End).Cast<Shift>()
                .Any(s => s.BreakStart <= DateTime.UtcNow && DateTime.UtcNow < s.BreakEnd));
        Employee employee = new()
        {
            Shifts =
            [
                new Shift
                {
                    Start = new DateTime(2026, 3, 1), End = new DateTime(2026, 4, 1),
                    BreakStart = new DateTime(2026, 3, 15, 12, 0, 0), BreakEnd = new DateTime(2026, 3, 15, 12, 10, 0)
                }
            ]
        };

        onBreak.Timeline(employee, From, To).SatisfiedDuration.ShouldBe(TimeSpan.FromMinutes(10));
    }

    [Fact]
    public void Timeline_Should_Not_Throw_For_A_Clock_Reading_Collection_Built_By_A_Non_Generic_Method()
    {
        // Enumerable.Range has no element type argument to read. Day 20 is in the range from 21 March.
        ISpecification<Employee> late = Spec.Where<Employee>(e => Enumerable.Range(0, DateTime.UtcNow.Day).Any(day => day >= 20));

        late.Timeline(new Employee(), From, To).SatisfiedDuration.ShouldBe(TimeSpan.FromDays(10) + TimeSpan.FromHours(13));
    }
}
