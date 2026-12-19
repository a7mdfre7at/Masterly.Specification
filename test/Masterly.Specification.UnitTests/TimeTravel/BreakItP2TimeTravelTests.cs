using Shouldly;

namespace Masterly.Specification.UnitTests;

// Break-it pass 2, area what-if-fixes: proofs for time travel.
public class BreakItP2TimeTravelTests
{
    private sealed class Subscription
    {
        public string Name { get; init; } = "";
        public DateTime StartsAt { get; init; }
        public DateTime EndsAt { get; init; }

        public override string ToString() => Name;
    }

    private sealed class Room
    {
        public List<Subscription> Bookings { get; init; } = [];
    }

    private sealed class Building
    {
        public List<Room> Rooms { get; init; } = [];
    }

    private sealed class FixedClock(DateTimeOffset now, TimeZoneInfo? zone = null) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;

        public override TimeZoneInfo LocalTimeZone => zone ?? TimeZoneInfo.Utc;
    }

    private static DateTimeOffset Utc(int year, int month, int day, int hour = 0, int minute = 0) =>
        new(year, month, day, hour, minute, 0, TimeSpan.Zero);

    private static readonly ISpecification<Subscription> Active =
        Spec.Where<Subscription>(s => s.StartsAt <= DateTime.UtcNow && DateTime.UtcNow < s.EndsAt);

    private static Subscription Short() =>
        new() { Name = "short", StartsAt = new DateTime(2026, 3, 10, 10, 5, 0), EndsAt = new DateTime(2026, 3, 10, 10, 15, 0) };

    private static Subscription Old(int i) =>
        new() { Name = "old" + i, StartsAt = new DateTime(2020, 1, 1).AddDays(i), EndsAt = new DateTime(2020, 1, 1).AddDays(i).AddMinutes(10) };

    // ---- A: NextChange / UpcomingChanges of a shifted specification apply the shift twice ----

    [Fact]
    public void A1_NextChange_Of_A_Shifted_Specification_Should_Start_From_Now()
    {
        var clock = new FixedClock(Utc(2026, 1, 1));
        ISpecification<Subscription> notEnded = Temporal<Subscription>.For(s => s.EndsAt, clock).InTheFuture();
        Subscription item = new() { EndsAt = new DateTime(2026, 1, 1, 1, 30, 0) };

        // "Still running an hour from now" stops being true at 00:30.
        ISpecification<Subscription> inAnHour = notEnded.Shifted(TimeSpan.FromHours(1));
        inAnHour.AsOf(Utc(2026, 1, 1, 0, 29)).IsSatisfiedBy(item).ShouldBeTrue();
        inAnHour.AsOf(Utc(2026, 1, 1, 0, 31)).IsSatisfiedBy(item).ShouldBeFalse();

        // Given the clock explicitly, the change is found.
        TimeChange? explicitClock = inAnHour.NextChange(item, TimeSpan.FromHours(2), clock);
        explicitClock.ShouldNotBeNull();
        explicitClock.At.ShouldBe(Utc(2026, 1, 1, 0, 30));

        // With the default clock (the one the specification was built with) it must be the same.
        TimeChange? change = inAnHour.NextChange(item, TimeSpan.FromHours(2));
        change.ShouldNotBeNull("the change at 00:30 is inside the next two hours");
        change.At.ShouldBe(Utc(2026, 1, 1, 0, 30));
    }

    [Fact]
    public void A2_NextChange_Of_Entering_Should_Be_The_First_Change_After_Now()
    {
        var clock = new FixedClock(Utc(2026, 1, 1));
        ISpecification<Subscription> started = Temporal<Subscription>.For(s => s.StartsAt, clock).InThePast();
        Subscription item = new() { StartsAt = new DateTime(2026, 1, 1, 1, 30, 0) };

        ISpecification<Subscription> entering = started.Entering(TimeSpan.FromHours(1));

        TimeChange expected = entering.NextChange(item, TimeSpan.FromHours(3), clock).ShouldNotBeNull();
        expected.BecomesSatisfied.ShouldBeTrue();

        TimeChange change = entering.NextChange(item, TimeSpan.FromHours(3)).ShouldNotBeNull();
        change.At.ShouldBe(expected.At);
        change.BecomesSatisfied.ShouldBeTrue();
    }

    [Fact]
    public void A3_UpcomingChanges_Of_A_Shifted_Specification_Should_Start_From_Now()
    {
        var clock = new FixedClock(Utc(2026, 1, 1));
        ISpecification<Subscription> notEnded = Temporal<Subscription>.For(s => s.EndsAt, clock).InTheFuture();
        Subscription[] items = [new() { Name = "a", EndsAt = new DateTime(2026, 1, 1, 1, 30, 0) }];

        IReadOnlyList<UpcomingChange<Subscription>> upcoming = items.UpcomingChanges(notEnded.Shifted(TimeSpan.FromHours(1)), TimeSpan.FromHours(2));

        upcoming.Count.ShouldBe(1);
        upcoming[0].Change.At.ShouldBe(Utc(2026, 1, 1, 0, 30));
    }

    [Fact]
    public void A4_NextChange_Of_Leaving_On_The_System_Clock_Should_Be_When_The_Object_Starts_Leaving()
    {
        DateTime now = DateTime.UtcNow;
        Subscription item = new() { StartsAt = now.AddDays(-1), EndsAt = now.AddDays(10) };

        // Active now and for ten more days: it starts "leaving within 7 days" in three days.
        TimeChange change = Active.Leaving(TimeSpan.FromDays(7)).NextChange(item, TimeSpan.FromDays(30)).ShouldNotBeNull();

        change.BecomesSatisfied.ShouldBeTrue($"reported {change.At:u} (now is {now:u})");
        (change.At - now).ShouldBeInRange(TimeSpan.FromDays(2.9), TimeSpan.FromDays(3.1));
    }

    // ---- B: the 64 element samples are handed out comparison by comparison ----

    private static readonly ISpecification<Room> Occupied =
        Spec.Where<Room>(r => r.Bookings.Any(b => b.StartsAt <= DateTime.UtcNow && DateTime.UtcNow < b.EndsAt));

    [Theory]
    [InlineData(32)]
    [InlineData(33)]
    [InlineData(40)]
    [InlineData(64)]
    public void B1_Timeline_Should_Find_A_Short_Booking_Whatever_Its_Position(int count)
    {
        // Every other booking lies years before the window.
        Room room = new() { Bookings = [.. Enumerable.Range(0, count - 1).Select(Old), Short()] };

        SpecificationTimeline timeline = Occupied.Timeline(room, Utc(2026, 1, 1), Utc(2027, 1, 1));

        timeline.SatisfiedDuration.ShouldBe(TimeSpan.FromMinutes(10), timeline.ToString());
    }

    [Fact]
    public void B2_Timeline_Should_Find_A_Short_Booking_First_Of_Sixty_Four()
    {
        Room room = new() { Bookings = [Short(), .. Enumerable.Range(0, 63).Select(Old)] };

        SpecificationTimeline timeline = Occupied.Timeline(room, Utc(2026, 1, 1), Utc(2027, 1, 1));

        timeline.SatisfiedDuration.ShouldBe(TimeSpan.FromMinutes(10), timeline.ToString());
    }

    [Fact]
    public void B3_Timeline_Through_ForAny_Should_Find_A_Short_Booking_Among_Forty()
    {
        Room room = new() { Bookings = [.. Enumerable.Range(0, 39).Select(Old), Short()] };

        SpecificationTimeline timeline = Active.ForAny((Room r) => r.Bookings).Timeline(room, Utc(2026, 1, 1), Utc(2027, 1, 1));

        timeline.SatisfiedDuration.ShouldBe(TimeSpan.FromMinutes(10), timeline.ToString());
    }

    [Fact]
    public void B4_A_Comparison_That_Does_Not_Read_The_Element_Should_Not_Use_Up_The_Element_Samples()
    {
        ISpecification<Room> occupied = Spec.Where<Room>(r =>
            r.Bookings.Any(b => DateTime.UtcNow >= new DateTime(2020, 1, 1) && b.StartsAt <= DateTime.UtcNow && DateTime.UtcNow < b.EndsAt));

        Room room = new() { Bookings = [.. Enumerable.Range(0, 31).Select(Old), Short()] };

        SpecificationTimeline timeline = occupied.Timeline(room, Utc(2026, 1, 1), Utc(2027, 1, 1));

        timeline.SatisfiedDuration.ShouldBe(TimeSpan.FromMinutes(10), timeline.ToString());
    }

    [Fact]
    public void B5_NextChange_After_A_Short_Booking_Should_Be_Its_End()
    {
        Room room = new() { Bookings = [.. Enumerable.Range(0, 39).Select(Old), Short()] };

        // From inside the booking, the next change is its end ten minutes later, not null.
        TimeChange? change = Occupied.NextChange(room, TimeSpan.FromDays(365), new FixedClock(Utc(2026, 3, 10, 10, 6)));

        change.ShouldNotBeNull();
        change.At.ShouldBe(Utc(2026, 3, 10, 10, 15));
    }

    // ---- C: comparisons under nested or filtered collection methods are not sampled per element ----

    [Fact]
    public void C1_Timeline_Should_Find_A_Short_Booking_Through_Nested_ForAny()
    {
        ISpecification<Building> occupied = Active.ForAny((Room r) => r.Bookings).ForAny((Building b) => b.Rooms);
        Building building = new() { Rooms = [new Room { Bookings = [Short()] }] };

        occupied.AsOf(Utc(2026, 3, 10, 10, 10)).IsSatisfiedBy(building).ShouldBeTrue();

        SpecificationTimeline timeline = occupied.Timeline(building, Utc(2026, 1, 1), Utc(2027, 1, 1));

        timeline.SatisfiedDuration.ShouldBe(TimeSpan.FromMinutes(10), timeline.ToString());
    }

    [Fact]
    public void C2_Timeline_Should_Find_A_Short_Booking_Behind_A_Where()
    {
        ISpecification<Room> occupied = Spec.Where<Room>(r =>
            r.Bookings.Where(b => b.Name != "cancelled").Any(b => b.StartsAt <= DateTime.UtcNow && DateTime.UtcNow < b.EndsAt));
        Room room = new() { Bookings = [Short()] };

        SpecificationTimeline timeline = occupied.Timeline(room, Utc(2026, 1, 1), Utc(2027, 1, 1));

        timeline.SatisfiedDuration.ShouldBe(TimeSpan.FromMinutes(10), timeline.ToString());
    }

    [Fact]
    public void C3_Timeline_Should_Find_A_Short_Booking_Behind_A_SelectMany()
    {
        ISpecification<Building> occupied = Spec.Where<Building>(x =>
            x.Rooms.SelectMany(r => r.Bookings).Any(b => b.StartsAt <= DateTime.UtcNow && DateTime.UtcNow < b.EndsAt));
        Building building = new() { Rooms = [new Room { Bookings = [Short()] }] };

        SpecificationTimeline timeline = occupied.Timeline(building, Utc(2026, 1, 1), Utc(2027, 1, 1));

        timeline.SatisfiedDuration.ShouldBe(TimeSpan.FromMinutes(10), timeline.ToString());
    }

    [Fact]
    public void C4_Timeline_Should_Find_A_Short_Booking_Through_List_Exists()
    {
        ISpecification<Room> occupied = Spec.Where<Room>(r =>
            r.Bookings.Exists(b => b.StartsAt <= DateTime.UtcNow && DateTime.UtcNow < b.EndsAt));
        Room room = new() { Bookings = [Short()] };

        SpecificationTimeline timeline = occupied.Timeline(room, Utc(2026, 1, 1), Utc(2027, 1, 1));

        timeline.SatisfiedDuration.ShouldBe(TimeSpan.FromMinutes(10), timeline.ToString());
    }

    // ---- D: compositions that should hold (controls) ----

    [Fact]
    public void D1_Shifted_Of_Shifted_Should_Add_Up_In_Every_Composition()
    {
        Subscription spring = new() { StartsAt = new DateTime(2026, 3, 1), EndsAt = new DateTime(2026, 6, 1) };
        ISpecification<Subscription> twice = Active.Shifted(TimeSpan.FromDays(3)).Shifted(TimeSpan.FromDays(4));

        twice.AsOf(Utc(2026, 5, 25)).IsSatisfiedBy(spring).ShouldBeFalse();
        twice.AsOf(Utc(2026, 5, 24)).IsSatisfiedBy(spring).ShouldBeTrue();
        twice.AsOf(Utc(2026, 5, 24)).AsOf(Utc(2030, 1, 1)).IsSatisfiedBy(spring).ShouldBeTrue();
        twice.AsOf(Utc(2026, 5, 24)).Shifted(TimeSpan.FromDays(100)).IsSatisfiedBy(spring).ShouldBeTrue();
        twice.AsOf(Utc(2026, 5, 24)).IsTimeDependent.ShouldBeFalse();

        SpecificationTimeline timeline = twice.Timeline(spring, Utc(2026, 1, 1), Utc(2027, 1, 1));
        timeline.Intervals.Select(i => (i.Start, i.End, i.IsSatisfied)).ShouldBe(
        [
            (Utc(2026, 1, 1), Utc(2026, 2, 22), false),
            (Utc(2026, 2, 22), Utc(2026, 5, 25), true),
            (Utc(2026, 5, 25), Utc(2027, 1, 1), false),
        ]);

        // Entering then AsOf, and Leaving of a shifted specification.
        Active.Entering(TimeSpan.FromDays(7)).Shifted(TimeSpan.FromDays(1)).AsOf(Utc(2026, 2, 20)).IsSatisfiedBy(spring).ShouldBeFalse();
        Active.Entering(TimeSpan.FromDays(7)).Shifted(TimeSpan.FromDays(1)).AsOf(Utc(2026, 2, 22)).IsSatisfiedBy(spring).ShouldBeTrue();
        Active.Shifted(TimeSpan.FromDays(1)).Leaving(TimeSpan.FromDays(7)).AsOf(Utc(2026, 5, 24)).IsSatisfiedBy(spring).ShouldBeTrue();
        Active.Shifted(TimeSpan.FromDays(1)).Leaving(TimeSpan.FromDays(7)).AsOf(Utc(2026, 5, 23)).IsSatisfiedBy(spring).ShouldBeFalse();

        // A pin inside a composite stays where it is, the rest moves.
        ISpecification<Subscription> mixed = Active.AsOf(Utc(2026, 4, 1)).And(Active);
        mixed.IsTimeDependent.ShouldBeTrue();
        mixed.AsOf(Utc(2026, 5, 1)).IsSatisfiedBy(spring).ShouldBeTrue();
        mixed.AsOf(Utc(2026, 7, 1)).IsSatisfiedBy(spring).ShouldBeFalse();
        mixed.Timeline(spring, Utc(2026, 1, 1), Utc(2027, 1, 1)).SatisfiedDuration.ShouldBe(TimeSpan.FromDays(92));
    }

    [Fact]
    public void D2_Timeline_With_Empty_And_Null_Collections_Should_Be_Flat()
    {
        Occupied.Timeline(new Room(), Utc(2026, 1, 1), Utc(2027, 1, 1)).IsNeverSatisfied.ShouldBeTrue();
        Occupied.Timeline(new Room { Bookings = null! }, Utc(2026, 1, 1), Utc(2027, 1, 1)).IsNeverSatisfied.ShouldBeTrue();

        ISpecification<Room> free = Spec.Where<Room>(r => r.Bookings.All(b => !(b.StartsAt <= DateTime.UtcNow && DateTime.UtcNow < b.EndsAt)));
        free.Timeline(new Room(), Utc(2026, 1, 1), Utc(2027, 1, 1)).IsAlwaysSatisfied.ShouldBeTrue();
    }
}
