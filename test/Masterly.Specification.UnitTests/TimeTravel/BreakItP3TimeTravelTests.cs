using Shouldly;

namespace Masterly.Specification.UnitTests;

// Break-it pass 3, area what-if-p2-fixes: proofs for time travel.
public class BreakItP3TimeTravelTests
{
    private sealed class Booking
    {
        public string Name { get; init; } = "";
        public DateTime StartsAt { get; init; }
        public DateTime EndsAt { get; init; }
        public bool Cancelled { get; init; }
        public List<Booking> Parts { get; init; } = [];

        public override string ToString() => Name;
    }

    private sealed class Room
    {
        public DateTime OpensAt { get; init; }
        public DateTime ClosesAt { get; init; }
        public List<Booking> Bookings { get; init; } = [];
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

    private static Booking Short(string name = "short") =>
        new() { Name = name, StartsAt = new DateTime(2026, 3, 10, 10, 5, 0), EndsAt = new DateTime(2026, 3, 10, 10, 15, 0) };

    private static Booking Old(int i) =>
        new() { Name = "old" + i, StartsAt = new DateTime(2020, 1, 1).AddDays(i), EndsAt = new DateTime(2020, 1, 1).AddDays(i).AddMinutes(10) };

    // ---- A: the collection of a collection method itself reads the clock ----

    [Fact]
    public void A1_Timeline_Should_Find_The_End_Of_A_Short_Booking_Behind_A_Time_Dependent_Where()
    {
        // "Some booking that has started has not ended yet."
        ISpecification<Room> occupied = Spec.Where<Room>(r =>
            r.Bookings.Where(b => b.StartsAt <= DateTime.UtcNow).Any(b => DateTime.UtcNow < b.EndsAt));
        Room room = new() { Bookings = [Short()] };

        occupied.AsOf(Utc(2026, 3, 10, 10, 4)).IsSatisfiedBy(room).ShouldBeFalse();
        occupied.AsOf(Utc(2026, 3, 10, 10, 10)).IsSatisfiedBy(room).ShouldBeTrue();
        occupied.AsOf(Utc(2026, 3, 10, 10, 16)).IsSatisfiedBy(room).ShouldBeFalse();

        SpecificationTimeline timeline = occupied.Timeline(room, Utc(2026, 1, 1), Utc(2027, 1, 1));

        timeline.SatisfiedDuration.ShouldBe(TimeSpan.FromMinutes(10), timeline.ToString());
    }

    [Fact]
    public void A2_Timeline_Should_Find_A_Short_Booking_Behind_A_Where_On_The_Other_Bound()
    {
        // "Some booking that has not ended yet has started."
        ISpecification<Room> occupied = Spec.Where<Room>(r =>
            r.Bookings.Where(b => DateTime.UtcNow < b.EndsAt).Any(b => b.StartsAt <= DateTime.UtcNow));
        Room room = new() { Bookings = [Short()] };

        SpecificationTimeline timeline = occupied.Timeline(room, Utc(2026, 1, 1), Utc(2027, 1, 1));
        timeline.SatisfiedDuration.ShouldBe(TimeSpan.FromMinutes(10), timeline.ToString());
    }

    [Fact]
    public void A3_Timeline_Should_Find_A_Short_Gap_Behind_A_Time_Dependent_Where_And_All()
    {
        // "Every started booking has ended": false only during the ten minutes.
        ISpecification<Room> idle = Spec.Where<Room>(r =>
            r.Bookings.Where(b => b.StartsAt <= DateTime.UtcNow).All(b => b.EndsAt <= DateTime.UtcNow));
        Room room = new() { Bookings = [Short()] };

        SpecificationTimeline timeline = idle.Timeline(room, Utc(2026, 1, 1), Utc(2027, 1, 1));
        (Utc(2027, 1, 1) - Utc(2026, 1, 1) - timeline.SatisfiedDuration).ShouldBe(TimeSpan.FromMinutes(10), timeline.ToString());
    }

    [Fact]
    public void A4_NextChange_From_Inside_Should_Be_The_End_Behind_A_Time_Dependent_Where()
    {
        ISpecification<Room> occupied = Spec.Where<Room>(r =>
            r.Bookings.Where(b => b.StartsAt <= DateTime.UtcNow).Any(b => DateTime.UtcNow < b.EndsAt));

        // A second, long booking keeps the room occupied again from 10:20: the end at 10:15 is a short gap.
        Room room = new()
        {
            Bookings =
            [
                Short(),
                new Booking { Name = "long", StartsAt = new DateTime(2026, 3, 10, 10, 20, 0), EndsAt = new DateTime(2026, 12, 1) }
            ]
        };

        TimeChange change = occupied.NextChange(room, TimeSpan.FromDays(100), new FixedClock(Utc(2026, 3, 10, 10, 6))).ShouldNotBeNull();
        change.At.ShouldBe(Utc(2026, 3, 10, 10, 15));
        change.BecomesSatisfied.ShouldBeFalse();
    }

    // ---- B: a comparison whose operand holds a lambda (Max, Min, First(predicate), OrderBy) ----

    [Fact]
    public void B1_Timeline_Should_Find_A_Short_Window_Between_Min_And_Max()
    {
        // "The event is running": between the start of its first session and the end of its last one.
        ISpecification<Room> running = Spec.Where<Room>(r =>
            r.Bookings.Min(b => b.StartsAt) <= DateTime.UtcNow && DateTime.UtcNow < r.Bookings.Max(b => b.EndsAt));
        Room room = new() { Bookings = [Short()] };

        running.AsOf(Utc(2026, 3, 10, 10, 10)).IsSatisfiedBy(room).ShouldBeTrue();

        SpecificationTimeline timeline = running.Timeline(room, Utc(2026, 1, 1), Utc(2027, 1, 1));

        timeline.SatisfiedDuration.ShouldBe(TimeSpan.FromMinutes(10), timeline.ToString());
    }

    [Fact]
    public void B2_Timeline_Should_Find_A_Short_Window_Of_The_Booking_Selected_By_A_Predicate()
    {
        ISpecification<Booking> active = Spec.Where<Booking>(b => b.StartsAt <= DateTime.UtcNow && DateTime.UtcNow < b.EndsAt);
        ISpecification<Room> mainIsActive = active.On((Room r) => r.Bookings.First(b => b.Name == "short"));
        Room room = new() { Bookings = [Old(1), Short()] };

        mainIsActive.AsOf(Utc(2026, 3, 10, 10, 10)).IsSatisfiedBy(room).ShouldBeTrue();

        SpecificationTimeline timeline = mainIsActive.Timeline(room, Utc(2026, 1, 1), Utc(2027, 1, 1));

        timeline.SatisfiedDuration.ShouldBe(TimeSpan.FromMinutes(10), timeline.ToString());
    }

    [Fact]
    public void B3_Timeline_Should_Find_The_End_When_Only_The_Root_Comparison_Is_Sampled()
    {
        ISpecification<Room> busy = Spec.Where<Room>(r =>
            r.OpensAt <= DateTime.UtcNow && DateTime.UtcNow < r.Bookings.Max(b => b.EndsAt));
        Room room = new() { OpensAt = new DateTime(2026, 3, 10, 10, 5, 0), Bookings = [Short()] };

        SpecificationTimeline timeline = busy.Timeline(room, Utc(2026, 1, 1), Utc(2027, 1, 1));

        timeline.SatisfiedDuration.ShouldBe(TimeSpan.FromMinutes(10), timeline.ToString());
    }

    [Fact]
    public void B4_Timeline_Should_Find_A_Short_Window_Under_A_Quantifier_With_An_Inner_Aggregate()
    {
        ISpecification<Room> busy = Spec.Where<Room>(r =>
            r.Bookings.Any(b => b.StartsAt <= DateTime.UtcNow && DateTime.UtcNow < b.Parts.Max(p => p.EndsAt)));
        Room room = new() { Bookings = [new Booking { StartsAt = new DateTime(2026, 3, 10, 10, 5, 0), Parts = [Short()] }] };

        SpecificationTimeline timeline = busy.Timeline(room, Utc(2026, 1, 1), Utc(2027, 1, 1));

        timeline.SatisfiedDuration.ShouldBe(TimeSpan.FromMinutes(10), timeline.ToString());
    }

    // ---- C: controls and cap boundaries ----

    [Fact]
    public void C1_Tuples_Should_Cover_Sixty_Four_Rooms_With_One_Booking_Each()
    {
        ISpecification<Building> occupied = Spec.Where<Building>(x =>
            x.Rooms.Any(r => r.Bookings.Any(b => b.StartsAt <= DateTime.UtcNow && DateTime.UtcNow < b.EndsAt)));
        Building building = new()
        {
            Rooms = [.. Enumerable.Range(0, 63).Select(i => new Room { Bookings = [Old(i)] }), new Room { Bookings = [Short()] }]
        };

        occupied.Timeline(building, Utc(2026, 1, 1), Utc(2027, 1, 1)).SatisfiedDuration.ShouldBe(TimeSpan.FromMinutes(10));
    }

    [Fact]
    public void C2b_Control_The_Same_Building_Through_SelectMany_Is_Sampled()
    {
        ISpecification<Building> occupied = Spec.Where<Building>(x =>
            x.Rooms.SelectMany(r => r.Bookings).Any(b => b.StartsAt <= DateTime.UtcNow && DateTime.UtcNow < b.EndsAt));
        Building building = new()
        {
            Rooms = [.. Enumerable.Range(0, 200).Select(_ => new Room()), new Room { Bookings = [Short()] }]
        };

        occupied.Timeline(building, Utc(2026, 1, 1), Utc(2027, 1, 1)).SatisfiedDuration.ShouldBe(TimeSpan.FromMinutes(10));
    }

    [Fact]
    public void C3_A_Root_Comparison_Inside_A_Quantifier_And_An_Element_Comparison_Should_Both_Be_Found()
    {
        ISpecification<Room> spec = Spec.Where<Room>(r =>
            r.Bookings.Any(b => b.StartsAt <= DateTime.UtcNow && DateTime.UtcNow < r.ClosesAt));
        Room room = new() { ClosesAt = new DateTime(2026, 3, 10, 10, 15, 0), Bookings = [Short()] };

        spec.Timeline(room, Utc(2026, 1, 1), Utc(2027, 1, 1)).SatisfiedDuration.ShouldBe(TimeSpan.FromMinutes(10));
    }

    [Fact]
    public void C4_Shifted_And_Pinned_Clocks_Should_Place_The_Change_Once()
    {
        ISpecification<Booking> active = Spec.Where<Booking>(b => b.StartsAt <= DateTime.UtcNow && DateTime.UtcNow < b.EndsAt);
        Booking booking = Short();

        // Pinned half: true (10:10). Moving half shifted by one hour: true from 09:05 to 09:15.
        ISpecification<Booking> mixed = active.AsOf(Utc(2026, 3, 10, 10, 10)).And(active.Shifted(TimeSpan.FromHours(1)));
        SpecificationTimeline timeline = mixed.Timeline(booking, Utc(2026, 1, 1), Utc(2027, 1, 1));

        timeline.Intervals.Where(i => i.IsSatisfied).Select(i => (i.Start, i.End)).ShouldBe([(Utc(2026, 3, 10, 9, 5), Utc(2026, 3, 10, 9, 15))]);

        TimeChange change = mixed.NextChange(booking, TimeSpan.FromDays(1), new FixedClock(Utc(2026, 3, 10, 9, 0))).ShouldNotBeNull();
        change.At.ShouldBe(Utc(2026, 3, 10, 9, 5));

        // Shifting a pinned-and-shifted composite moves only the moving half.
        ISpecification<Booking> again = mixed.Shifted(TimeSpan.FromHours(1));
        again.Timeline(booking, Utc(2026, 1, 1), Utc(2027, 1, 1)).Intervals.Where(i => i.IsSatisfied).Select(i => (i.Start, i.End))
            .ShouldBe([(Utc(2026, 3, 10, 8, 5), Utc(2026, 3, 10, 8, 15))]);
    }

    [Fact]
    public void C5_Select_Of_Dates_Should_Be_Sampled()
    {
        ISpecification<Room> spec = Spec.Where<Room>(r =>
            r.Bookings.Select(b => b.StartsAt).Any(s => s <= DateTime.UtcNow) && r.Bookings.Select(b => b.EndsAt).All(e => DateTime.UtcNow < e));
        Room room = new() { Bookings = [Short()] };

        spec.Timeline(room, Utc(2026, 1, 1), Utc(2027, 1, 1)).SatisfiedDuration.ShouldBe(TimeSpan.FromMinutes(10));
    }

    [Fact]
    public void C6_Count_Comparisons_Should_Be_Sampled_Per_Element()
    {
        ISpecification<Room> spec = Spec.Where<Room>(r =>
            r.Bookings.Count(b => b.StartsAt <= DateTime.UtcNow) > r.Bookings.Count(b => b.EndsAt <= DateTime.UtcNow));
        Room room = new() { Bookings = [Short(), Old(1)] };

        spec.Timeline(room, Utc(2026, 1, 1), Utc(2027, 1, 1)).SatisfiedDuration.ShouldBe(TimeSpan.FromMinutes(10));
    }

    // ---- D: more shapes ----

    private sealed class Calendar
    {
        public List<DateTime?> Dates { get; init; } = [];
        public Dictionary<string, Booking> Named { get; init; } = [];
    }

    public static TheoryData<string> Shapes =>
        ["nullable-dates", "dictionary", "group-by", "to-array-exists", "root-list", "ignores-element", "take", "order-by-any", "concat", "nested-where"];

    [Theory]
    [MemberData(nameof(Shapes))]
    public void D1_Timeline_Should_Find_The_Ten_Minutes_In_Every_Supported_Shape(string shape)
    {
        DateTime start = Short().StartsAt, end = Short().EndsAt;
        DateTimeOffset from = Utc(2026, 1, 1), to = Utc(2027, 1, 1);
        SpecificationTimeline timeline;

        switch (shape)
        {
            case "nullable-dates":
                timeline = Spec.Where<Calendar>(c => c.Dates.Any(d => d <= DateTime.UtcNow) && c.Dates.Any(d => DateTime.UtcNow < d))
                    .Timeline(new Calendar { Dates = [null, start, end] }, from, to);
                break;
            case "dictionary":
                timeline = Spec.Where<Calendar>(c => c.Named.Any(p => p.Value.StartsAt <= DateTime.UtcNow && DateTime.UtcNow < p.Value.EndsAt))
                    .Timeline(new Calendar { Named = { ["a"] = Short() } }, from, to);
                break;
            case "group-by":
                timeline = Spec.Where<Room>(r => r.Bookings.GroupBy(b => b.Name).Any(g => g.Any(b => b.StartsAt <= DateTime.UtcNow && DateTime.UtcNow < b.EndsAt)))
                    .Timeline(new Room { Bookings = [Old(1), Short()] }, from, to);
                break;
            case "to-array-exists":
                timeline = Spec.Where<Room>(r => Array.Exists(r.Bookings.ToArray(), b => b.StartsAt <= DateTime.UtcNow && DateTime.UtcNow < b.EndsAt))
                    .Timeline(new Room { Bookings = [Old(1), Short()] }, from, to);
                break;
            case "root-list":
                timeline = Spec.Where<List<Booking>>(l => l.Any(b => b.StartsAt <= DateTime.UtcNow && DateTime.UtcNow < b.EndsAt))
                    .Timeline([Old(1), Short()], from, to);
                break;
            case "ignores-element":
                timeline = Spec.Where<Room>(r => r.Bookings.Any(b => r.OpensAt <= DateTime.UtcNow && DateTime.UtcNow < r.ClosesAt))
                    .Timeline(new Room { OpensAt = start, ClosesAt = end, Bookings = [Old(1)] }, from, to);
                break;
            case "take":
                timeline = Spec.Where<Room>(r => r.Bookings.Skip(1).Take(5).Any(b => b.StartsAt <= DateTime.UtcNow && DateTime.UtcNow < b.EndsAt))
                    .Timeline(new Room { Bookings = [Old(1), Short()] }, from, to);
                break;
            case "order-by-any":
                timeline = Spec.Where<Room>(r => r.Bookings.OrderBy(b => b.StartsAt).Any(b => b.StartsAt <= DateTime.UtcNow && DateTime.UtcNow < b.EndsAt))
                    .Timeline(new Room { Bookings = [Old(1), Short()] }, from, to);
                break;
            case "concat":
                timeline = Spec.Where<Building>(x => x.Rooms.First().Bookings.Concat(x.Rooms.Last().Bookings).Any(b => b.StartsAt <= DateTime.UtcNow && DateTime.UtcNow < b.EndsAt))
                    .Timeline(new Building { Rooms = [new Room { Bookings = [Old(1)] }, new Room { Bookings = [Short()] }] }, from, to);
                break;
            default:
                timeline = Spec.Where<Building>(x => x.Rooms.Where(r => r.Bookings.Any(b => !b.Cancelled)).Any(r => r.Bookings.Where(b => !b.Cancelled).Any(b => b.StartsAt <= DateTime.UtcNow && DateTime.UtcNow < b.EndsAt)))
                    .Timeline(new Building { Rooms = [new Room { Bookings = [Old(1)] }, new Room { Bookings = [Short()] }] }, from, to);
                break;
        }

        timeline.SatisfiedDuration.ShouldBe(TimeSpan.FromMinutes(10), timeline.ToString());
    }

    [Fact]
    public void A5_UpcomingChanges_Should_Not_Depend_On_The_Item_Examined_Before()
    {
        ISpecification<Room> occupied = Spec.Where<Room>(r =>
            r.Bookings.Where(b => b.StartsAt <= DateTime.UtcNow).Any(b => DateTime.UtcNow < b.EndsAt));

        Room room = new()
        {
            Bookings =
            [
                Short(),
                new Booking { Name = "long", StartsAt = new DateTime(2026, 3, 10, 10, 20, 0), EndsAt = new DateTime(2026, 12, 1) }
            ]
        };
        Room other = new() { Bookings = [new Booking { Name = "other", StartsAt = new DateTime(2026, 4, 1), EndsAt = new DateTime(2026, 4, 2) }] };
        FixedClock clock = new(Utc(2026, 3, 10, 10, 6));

        DateTimeOffset? alone = new[] { room }.UpcomingChanges(occupied, TimeSpan.FromDays(100), clock)
            .Where(c => ReferenceEquals(c.Item, room)).Select(c => (DateTimeOffset?)c.Change.At).FirstOrDefault();
        DateTimeOffset? second = new[] { other, room }.UpcomingChanges(occupied, TimeSpan.FromDays(100), clock)
            .Where(c => ReferenceEquals(c.Item, room)).Select(c => (DateTimeOffset?)c.Change.At).FirstOrDefault();

        second.ShouldBe(alone, "the same room, clock and window");
        alone.ShouldBe(Utc(2026, 3, 10, 10, 15));
    }
}
