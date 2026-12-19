using Shouldly;

namespace Masterly.Specification.UnitTests;

// Break-it pass 4, area what-if-p3-fixes: proofs for time travel.
public class BreakItP4TimeTravelTests
{
    private sealed class Shift
    {
        public string Name { get; init; } = "";
        public DateTime Start { get; init; }
        public DateTime End { get; init; }
        public DateTime BreakStart { get; init; }
        public DateTime BreakEnd { get; init; }

        public override string ToString() => Name;
    }

    private sealed class Employee
    {
        public List<Shift> Shifts { get; init; } = [];
    }

    private sealed class Slot(DateTime start, DateTime end)
    {
        public DateTime Start { get; } = start;
        public DateTime End { get; } = end;
    }

    private sealed class Room
    {
        public List<Shift> Bookings { get; init; } = [];
    }

    private sealed class Building
    {
        public List<Room> Rooms { get; init; } = [];
    }

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;

        public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;
    }

    private static DateTimeOffset Utc(int year, int month, int day, int hour = 0, int minute = 0) =>
        new(year, month, day, hour, minute, 0, TimeSpan.Zero);

    private static Shift Day10() => new()
    {
        Name = "day10",
        Start = new DateTime(2026, 3, 10, 9, 0, 0),
        End = new DateTime(2026, 3, 10, 17, 0, 0),
        BreakStart = new DateTime(2026, 3, 10, 12, 10, 0),
        BreakEnd = new DateTime(2026, 3, 10, 12, 25, 0)
    };

    // ---- A: an element that is in a clock-reading source only inside the window ----

    // "On a break": some shift in progress has its break in progress.
    private static ISpecification<Employee> OnBreak() => Spec.Where<Employee>(e =>
        e.Shifts.Where(s => s.Start <= DateTime.UtcNow && DateTime.UtcNow < s.End)
            .Any(s => s.BreakStart <= DateTime.UtcNow && DateTime.UtcNow < s.BreakEnd));

    // The same rule without the redundant filter.
    private static ISpecification<Employee> OnBreakPlain() => Spec.Where<Employee>(e =>
        e.Shifts.Any(s => s.Start <= DateTime.UtcNow && DateTime.UtcNow < s.End
            && s.BreakStart <= DateTime.UtcNow && DateTime.UtcNow < s.BreakEnd));

    // Six day shifts, 1 to 6 March, 09:00 to 17:00, each with a break from 12:20 to 12:35.
    private static Employee SixShifts() => new()
    {
        Shifts =
        [
            .. Enumerable.Range(1, 6).Select(day => new Shift
            {
                Name = "march" + day,
                Start = new DateTime(2026, 3, day, 9, 0, 0),
                End = new DateTime(2026, 3, day, 17, 0, 0),
                BreakStart = new DateTime(2026, 3, day, 12, 20, 0),
                BreakEnd = new DateTime(2026, 3, day, 12, 35, 0)
            })
        ]
    };

    [Fact]
    public void A1_Timeline_Should_Find_The_Breaks_Of_The_Shifts_That_Start_Inside_The_Window()
    {
        ISpecification<Employee> onBreak = OnBreak();
        Employee employee = SixShifts();

        // 1 March 13:00: the first shift is in progress (the collection is not empty), its break is over.
        DateTimeOffset from = Utc(2026, 3, 1, 13), to = Utc(2026, 3, 31, 13);
        onBreak.AsOf(Utc(2026, 3, 2, 12, 25)).IsSatisfiedBy(employee).ShouldBeTrue();
        onBreak.AsOf(Utc(2026, 3, 4, 12, 25)).IsSatisfiedBy(employee).ShouldBeTrue();

        SpecificationTimeline timeline = onBreak.Timeline(employee, from, to);

        // Five breaks are left: 2 to 6 March.
        timeline.SatisfiedDuration.ShouldBe(TimeSpan.FromMinutes(75), timeline.ToString());
    }

    [Fact]
    public void A1b_Control_The_Same_Rule_Without_The_Where_Finds_All_Five()
    {
        OnBreakPlain().Timeline(SixShifts(), Utc(2026, 3, 1, 13), Utc(2026, 3, 31, 13)).SatisfiedDuration.ShouldBe(TimeSpan.FromMinutes(75));
    }

    [Fact]
    public void A2_NextChange_Should_Be_Tomorrows_Break_Not_A_Later_One()
    {
        TimeChange? change = OnBreak().NextChange(SixShifts(), TimeSpan.FromDays(30), new FixedClock(Utc(2026, 3, 1, 13)));

        change.ShouldNotBeNull();
        change.At.ShouldBe(Utc(2026, 3, 2, 12, 20), "the next break starts on 2 March at 12:20");
    }

    [Fact]
    public void A2b_Control_The_Same_Rule_Without_The_Where_Finds_Tomorrows_Break()
    {
        OnBreakPlain().NextChange(SixShifts(), TimeSpan.FromDays(30), new FixedClock(Utc(2026, 3, 1, 13)))!.At.ShouldBe(Utc(2026, 3, 2, 12, 20));
    }

    [Fact]
    public void A3_UpcomingChanges_Should_Report_Tomorrows_Break()
    {
        Employee employee = SixShifts();

        IReadOnlyList<UpcomingChange<Employee>> changes =
            new[] { employee }.UpcomingChanges(OnBreak(), TimeSpan.FromDays(30), new FixedClock(Utc(2026, 3, 1, 13)));

        changes.Count.ShouldBe(1);
        changes[0].Change.At.ShouldBe(Utc(2026, 3, 2, 12, 20));
    }

    [Fact]
    public void A4_Timeline_Should_Find_The_Short_Stay_Of_The_Next_Unfinished_Booking()
    {
        // "The next booking that has not ended has started."
        ISpecification<Room> inUse = Spec.Where<Room>(r =>
            r.Bookings.OrderBy(b => b.Start).SkipWhile(b => b.End <= DateTime.UtcNow).Take(1).Any(b => b.Start <= DateTime.UtcNow));
        Room room = new()
        {
            Bookings =
            [
                new Shift { Name = "first", Start = new DateTime(2026, 2, 1, 10, 5, 0), End = new DateTime(2026, 2, 1, 10, 15, 0) },
                new Shift { Name = "second", Start = new DateTime(2026, 3, 10, 10, 5, 0), End = new DateTime(2026, 3, 10, 10, 15, 0) },
                new Shift { Name = "third", Start = new DateTime(2026, 6, 10, 10, 5, 0), End = new DateTime(2026, 6, 10, 10, 15, 0) }
            ]
        };

        inUse.AsOf(Utc(2026, 3, 10, 10, 10)).IsSatisfiedBy(room).ShouldBeTrue();

        SpecificationTimeline timeline = inUse.Timeline(room, Utc(2026, 1, 1), Utc(2027, 1, 1));

        timeline.SatisfiedDuration.ShouldBe(TimeSpan.FromMinutes(30), timeline.ToString());
    }

    // ---- B: a projected inner source doubles the tuples, so 40 tuples no longer fit the cap of 64 ----

    private static Building Rooms(int rooms, int bookingsPerRoom)
    {
        Building building = new();
        for (int r = 0; r < rooms; r++)
        {
            Room room = new();
            for (int b = 0; b < bookingsPerRoom; b++)
            {
                DateTime start = new DateTime(2020, 1, 1).AddDays(r * 10 + b);
                room.Bookings.Add(new Shift { Name = $"old{r}.{b}", Start = start, End = start.AddMinutes(10) });
            }

            building.Rooms.Add(room);
        }

        // The last booking of the last room is the only one inside the window.
        building.Rooms[^1].Bookings[^1] = new Shift
        {
            Name = "short",
            Start = new DateTime(2026, 3, 10, 10, 5, 0),
            End = new DateTime(2026, 3, 10, 10, 15, 0)
        };
        return building;
    }

    [Theory]
    [InlineData(4, 8)]
    [InlineData(5, 8)]
    [InlineData(8, 8)]
    public void B1_Timeline_Should_Sample_All_Tuples_Under_The_Cap_When_The_Inner_Source_Is_Projected(int rooms, int bookingsPerRoom)
    {
        // rooms * bookingsPerRoom <= 64 element tuples: within the documented cap.
        ISpecification<Building> occupied = Spec.Where<Building>(x =>
            x.Rooms.Any(r => r.Bookings.Select(b => new Slot(b.Start, b.End)).Any(s => s.Start <= DateTime.UtcNow && DateTime.UtcNow < s.End)));
        Building building = Rooms(rooms, bookingsPerRoom);

        occupied.AsOf(Utc(2026, 3, 10, 10, 10)).IsSatisfiedBy(building).ShouldBeTrue();

        SpecificationTimeline timeline = occupied.Timeline(building, Utc(2026, 1, 1), Utc(2027, 1, 1));

        timeline.SatisfiedDuration.ShouldBe(TimeSpan.FromMinutes(10), timeline.ToString());
    }

    [Theory]
    [InlineData(5, 8)]
    [InlineData(8, 8)]
    public void B1b_Control_The_Same_Building_Without_The_Projection_Is_Found(int rooms, int bookingsPerRoom)
    {
        ISpecification<Building> occupied = Spec.Where<Building>(x =>
            x.Rooms.Any(r => r.Bookings.Any(s => s.Start <= DateTime.UtcNow && DateTime.UtcNow < s.End)));

        occupied.Timeline(Rooms(rooms, bookingsPerRoom), Utc(2026, 1, 1), Utc(2027, 1, 1)).SatisfiedDuration.ShouldBe(TimeSpan.FromMinutes(10));
    }

    // ---- C: elements that are equal to each other are sampled once ----

    private sealed class Visit
    {
        public int Id { get; init; }
        public DateTime From { get; init; }
        public DateTime Until { get; init; }

        // An entity: equal when the identifier is. Unsaved visits all have identifier 0.
        public override bool Equals(object? obj) => obj is Visit other && other.Id == Id;

        public override int GetHashCode() => Id;
    }

    private sealed class Patient
    {
        public List<Visit> Visits { get; init; } = [];
    }

    [Fact]
    public void C1_Timeline_Should_Sample_Every_Element_When_Elements_Compare_Equal()
    {
        ISpecification<Patient> visiting = Spec.Where<Patient>(p => p.Visits.Any(v => v.From <= DateTime.UtcNow && DateTime.UtcNow < v.Until));
        Patient patient = new()
        {
            Visits =
            [
                new Visit { From = new DateTime(2020, 1, 1), Until = new DateTime(2020, 1, 2) },
                new Visit { From = new DateTime(2026, 3, 10, 10, 5, 0), Until = new DateTime(2026, 3, 10, 10, 15, 0) }
            ]
        };

        visiting.AsOf(Utc(2026, 3, 10, 10, 10)).IsSatisfiedBy(patient).ShouldBeTrue();

        SpecificationTimeline timeline = visiting.Timeline(patient, Utc(2026, 1, 1), Utc(2027, 1, 1));

        timeline.SatisfiedDuration.ShouldBe(TimeSpan.FromMinutes(10), timeline.ToString());
    }

    [Fact]
    public void C1b_Control_The_Same_Visits_With_Different_Identifiers_Are_Found()
    {
        ISpecification<Patient> visiting = Spec.Where<Patient>(p => p.Visits.Any(v => v.From <= DateTime.UtcNow && DateTime.UtcNow < v.Until));
        Patient patient = new()
        {
            Visits =
            [
                new Visit { Id = 1, From = new DateTime(2020, 1, 1), Until = new DateTime(2020, 1, 2) },
                new Visit { Id = 2, From = new DateTime(2026, 3, 10, 10, 5, 0), Until = new DateTime(2026, 3, 10, 10, 15, 0) }
            ]
        };

        visiting.Timeline(patient, Utc(2026, 1, 1), Utc(2027, 1, 1)).SatisfiedDuration.ShouldBe(TimeSpan.FromMinutes(10));
    }
}
