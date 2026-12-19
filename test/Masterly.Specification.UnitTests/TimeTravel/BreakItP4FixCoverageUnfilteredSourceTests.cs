using Shouldly;

namespace Masterly.Specification.UnitTests;

// Coverage for BI-4.16: the collection a clock-reading source is built from is sampled too.
public class BreakItP4FixCoverageUnfilteredSourceTests
{
    private sealed class Shift
    {
        public DateTime Start { get; init; }
        public DateTime End { get; init; }
        public DateTime BreakStart { get; init; }
        public DateTime BreakEnd { get; init; }
    }

    private sealed class Slot(DateTime start, DateTime end)
    {
        public DateTime Start { get; } = start;
        public DateTime End { get; } = end;
    }

    private sealed class Employee
    {
        public List<Shift> Shifts { get; init; } = [];
        public List<Shift> Spare { get; init; } = [];
    }

    private static readonly DateTimeOffset From = new(2026, 3, 1, 12, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset To = new(2026, 3, 1, 14, 0, 0, TimeSpan.Zero);

    // One shift in progress across the whole window, with a break from 12:20 to 12:35.
    private static Employee OneShift() => new()
    {
        Shifts =
        [
            new Shift
            {
                Start = new DateTime(2026, 3, 1, 9, 0, 0),
                End = new DateTime(2026, 3, 1, 17, 0, 0),
                BreakStart = new DateTime(2026, 3, 1, 12, 20, 0),
                BreakEnd = new DateTime(2026, 3, 1, 12, 35, 0)
            }
        ]
    };

    [Fact]
    public void Timeline_Should_Be_Unsatisfied_When_The_Filtered_Collection_Is_Null()
    {
        ISpecification<Employee> onBreak = Spec.Where<Employee>(e =>
            e.Shifts.Where(s => s.Start <= DateTime.UtcNow && DateTime.UtcNow < s.End)
                .Any(s => s.BreakStart <= DateTime.UtcNow && DateTime.UtcNow < s.BreakEnd));

        onBreak.Timeline(new Employee { Shifts = null! }, From, To).SatisfiedDuration.ShouldBe(TimeSpan.Zero);
    }

    [Fact]
    public void Timeline_Should_Find_The_Break_When_The_Source_Changes_The_Element_Type()
    {
        ISpecification<Employee> onBreak = Spec.Where<Employee>(e =>
            e.Shifts.Where(s => s.Start <= DateTime.UtcNow && DateTime.UtcNow < s.End)
                .Select(s => new Slot(s.BreakStart, s.BreakEnd))
                .Any(b => b.Start <= DateTime.UtcNow && DateTime.UtcNow < b.End));

        onBreak.Timeline(OneShift(), From, To).SatisfiedDuration.ShouldBe(TimeSpan.FromMinutes(15));
    }

    [Fact]
    public void Timeline_Should_Find_The_Break_When_The_Source_Is_A_Clock_Reading_Conditional()
    {
        ISpecification<Employee> onBreak = Spec.Where<Employee>(e =>
            (DateTime.UtcNow.Year > 2000 ? e.Shifts : e.Spare)
                .Any(s => s.BreakStart <= DateTime.UtcNow && DateTime.UtcNow < s.BreakEnd));

        onBreak.Timeline(OneShift(), From, To).SatisfiedDuration.ShouldBe(TimeSpan.FromMinutes(15));
    }

    [Fact]
    public void Timeline_Should_Find_The_Break_When_The_Source_Is_Not_An_Enumerable_Call()
    {
        ISpecification<Employee> onBreak = Spec.Where<Employee>(e =>
            e.Shifts.FindAll(s => s.Start <= DateTime.UtcNow && DateTime.UtcNow < s.End)
                .Any(s => s.BreakStart <= DateTime.UtcNow && DateTime.UtcNow < s.BreakEnd));

        onBreak.Timeline(OneShift(), From, To).SatisfiedDuration.ShouldBe(TimeSpan.FromMinutes(15));
    }
}
