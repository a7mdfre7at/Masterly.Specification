using System.Diagnostics;
using Shouldly;

namespace Masterly.Specification.UnitTests;

// Break-it pass 1, area what-if-engines: proofs for time travel.
public class BreakItTimeTravelTests
{
    private sealed class Subscription
    {
        public string Name { get; init; } = "";
        public DateTime StartsAt { get; init; }
        public DateTime EndsAt { get; init; }
        public DateOnly Day { get; init; }

        public override string ToString() => Name;
    }

    private sealed class Room
    {
        public List<Subscription> Bookings { get; init; } = [];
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

    private static readonly Subscription Spring = new()
    {
        Name = "Spring",
        StartsAt = new DateTime(2026, 3, 1),
        EndsAt = new DateTime(2026, 6, 1)
    };

    // ---- Finding: a shift is lost when the clock is substituted again ----

    [Fact]
    public void Shifted_Then_AsOf_Should_Evaluate_At_The_Shifted_Instant()
    {
        // A week after 28 May is 4 June, when Spring is over.
        Active.AsOf(Utc(2026, 6, 4)).IsSatisfiedBy(Spring).ShouldBeFalse();

        Active.Shifted(TimeSpan.FromDays(7)).AsOf(Utc(2026, 5, 28)).IsSatisfiedBy(Spring).ShouldBeFalse();
    }

    [Fact]
    public void Leaving_AsOf_A_Report_Date_Should_Find_What_Was_About_To_Lapse()
    {
        // On 28 May Spring was active and seven days later it was not.
        Active.AsOf(Utc(2026, 5, 28)).IsSatisfiedBy(Spring).ShouldBeTrue();
        Active.AsOf(Utc(2026, 6, 4)).IsSatisfiedBy(Spring).ShouldBeFalse();

        Active.Leaving(TimeSpan.FromDays(7)).AsOf(Utc(2026, 5, 28)).IsSatisfiedBy(Spring).ShouldBeTrue();
    }

    [Fact]
    public void Entering_AsOf_A_Report_Date_Should_Find_What_Was_About_To_Start()
    {
        Active.Entering(TimeSpan.FromDays(7)).AsOf(Utc(2026, 2, 25)).IsSatisfiedBy(Spring).ShouldBeTrue();
    }

    [Fact]
    public void Timeline_Of_A_Shifted_Specification_Should_Be_Shifted()
    {
        SpecificationTimeline timeline = Active.Shifted(TimeSpan.FromDays(30)).Timeline(Spring, Utc(2026, 1, 1), Utc(2027, 1, 1));

        // "Active thirty days from now" holds from 30 January to 2 May.
        timeline.Intervals.Select(i => (i.Start, i.End, i.IsSatisfied)).ShouldBe(
        [
            (Utc(2026, 1, 1), Utc(2026, 1, 30), false),
            (Utc(2026, 1, 30), Utc(2026, 5, 2), true),
            (Utc(2026, 5, 2), Utc(2027, 1, 1), false),
        ]);
    }

    [Fact]
    public void NextChange_Of_Leaving_Should_Be_When_The_Object_Starts_Leaving()
    {
        var clock = new FixedClock(Utc(2026, 5, 1));

        TimeChange? change = Active.Leaving(TimeSpan.FromDays(7)).NextChange(Spring, TimeSpan.FromDays(60), clock);

        change.ShouldNotBeNull();
        change.At.ShouldBe(Utc(2026, 5, 25));
        change.BecomesSatisfied.ShouldBeTrue();
    }

    // ---- Finding: an instant pinned with AsOf is moved by later time travel ----

    [Fact]
    public void A_Pinned_Specification_Should_Not_Be_Time_Dependent()
    {
        ISpecification<Subscription> pinned = Active.AsOf(Utc(2026, 4, 1));

        pinned.IsTimeDependent.ShouldBeFalse();
    }

    [Fact]
    public void Timeline_Should_Not_Move_A_Clock_Pinned_With_AsOf()
    {
        ISpecification<Subscription> wasActiveInApril = Active.AsOf(Utc(2026, 4, 1));

        SpecificationTimeline timeline = wasActiveInApril.Timeline(Spring, Utc(2026, 1, 1), Utc(2027, 1, 1));

        timeline.IsAlwaysSatisfied.ShouldBeTrue(timeline.ToString());
    }

    [Fact]
    public void Shifted_Should_Not_Move_A_Clock_Pinned_With_AsOf()
    {
        // "Was active on 1 April and is active now", asked ninety days ahead: the April half must not move.
        ISpecification<Subscription> rule = Active.AsOf(Utc(2026, 4, 1)).And(Spec.Where<Subscription>(s => s.Name != ""));

        rule.IsSatisfiedBy(Spring).ShouldBeTrue();
        rule.Shifted(TimeSpan.FromDays(90)).IsSatisfiedBy(Spring).ShouldBeTrue();
    }

    // ---- Finding: comparisons inside Any/All are not sampled on their own ----

    [Fact]
    public void Timeline_Should_Find_A_Ten_Minute_Window_Inside_A_Collection_Condition()
    {
        ISpecification<Room> occupied =
            Spec.Where<Room>(r => r.Bookings.Any(b => b.StartsAt <= DateTime.UtcNow && DateTime.UtcNow < b.EndsAt));

        Room room = new()
        {
            Bookings = [new Subscription { StartsAt = new DateTime(2026, 3, 10, 10, 5, 0), EndsAt = new DateTime(2026, 3, 10, 10, 15, 0) }]
        };

        occupied.AsOf(Utc(2026, 3, 10, 10, 10)).IsSatisfiedBy(room).ShouldBeTrue();

        SpecificationTimeline timeline = occupied.Timeline(room, Utc(2026, 1, 1), Utc(2027, 1, 1));

        timeline.SatisfiedDuration.ShouldBe(TimeSpan.FromMinutes(10), timeline.ToString());
    }

    [Fact]
    public void Timeline_Should_Find_A_Ten_Minute_Window_Through_ForAny()
    {
        ISpecification<Room> occupied = Active.ForAny((Room r) => r.Bookings);

        Room room = new()
        {
            Bookings = [new Subscription { StartsAt = new DateTime(2026, 3, 10, 10, 5, 0), EndsAt = new DateTime(2026, 3, 10, 10, 15, 0) }]
        };

        SpecificationTimeline timeline = occupied.Timeline(room, Utc(2026, 1, 1), Utc(2027, 1, 1));

        timeline.SatisfiedDuration.ShouldBe(TimeSpan.FromMinutes(10), timeline.ToString());
    }

    [Fact]
    public void NextChange_Should_Find_A_Ten_Minute_Window_Through_ForAny()
    {
        ISpecification<Room> occupied = Active.ForAny((Room r) => r.Bookings);

        Room room = new()
        {
            Bookings = [new Subscription { StartsAt = new DateTime(2026, 3, 10, 10, 5, 0), EndsAt = new DateTime(2026, 3, 10, 10, 15, 0) }]
        };

        TimeChange? change = occupied.NextChange(room, TimeSpan.FromDays(365), new FixedClock(Utc(2026, 1, 1)));

        change.ShouldNotBeNull();
        change.At.ShouldBe(Utc(2026, 3, 10, 10, 5));
    }

    // ---- Exploration: extremes ----

    [Fact]
    public void Explore_Timeline_Over_All_Of_Time()
    {
        Stopwatch watch = Stopwatch.StartNew();
        SpecificationTimeline timeline = Active.Timeline(Spring, DateTimeOffset.MinValue, DateTimeOffset.MaxValue);
        watch.Stop();

        timeline.Intervals.Count.ShouldBe(3, timeline.ToString());
        timeline.Intervals[1].Start.ShouldBe(Utc(2026, 3, 1));
        timeline.Intervals[1].End.ShouldBe(Utc(2026, 6, 1));
        watch.Elapsed.ShouldBeLessThan(TimeSpan.FromSeconds(20));
    }

    [Fact]
    public void Explore_Relative_Builders_Over_All_Of_Time()
    {
        var clock = new FixedClock(Utc(2026, 1, 1), TimeZoneInfo.CreateCustomTimeZone("plus14", TimeSpan.FromHours(14), "plus14", "plus14"));
        ISpecification<Subscription> recent = Temporal<Subscription>.For(s => s.StartsAt, clock).WithinLast(TimeSpan.FromDays(30))
            .Or(Temporal<Subscription>.For(s => s.StartsAt, clock).Today())
            .Or(Temporal<Subscription>.For(s => s.StartsAt, clock).WithinNext(TimeSpan.FromDays(30)));

        SpecificationTimeline timeline = recent.Timeline(Spring, DateTimeOffset.MinValue, DateTimeOffset.MaxValue);

        // StartsAt = 1 March 2026: within next 30 days from 30 Jan (exclusive) and within last 30 days until 31 March.
        timeline.Intervals.Count.ShouldBe(3, timeline.ToString());
        timeline.Intervals[1].Start.ShouldBe(Utc(2026, 1, 30).AddTicks(1));
        timeline.Intervals[1].End.ShouldBe(Utc(2026, 3, 31));
    }

    [Fact]
    public void Explore_Today_Across_Daylight_Saving()
    {
        TimeZoneInfo newYork = TimeZoneInfo.FindSystemTimeZoneById("America/New_York");
        var clock = new FixedClock(Utc(2026, 1, 1), newYork);
        ISpecification<Subscription> today = Temporal<Subscription>.For(s => s.StartsAt, clock).Today();

        // 8 March 2026 is the 23-hour day in New York; 1 November 2026 the 25-hour day.
        SpecificationTimeline spring = today.Timeline(new Subscription { StartsAt = new DateTime(2026, 3, 8, 12, 0, 0) }, Utc(2026, 3, 1), Utc(2026, 3, 20));
        spring.Intervals.Count.ShouldBe(3, spring.ToString());
        spring.Intervals[1].Start.ShouldBe(Utc(2026, 3, 8, 5));
        spring.Intervals[1].End.ShouldBe(Utc(2026, 3, 9, 4));

        SpecificationTimeline autumn = today.Timeline(new Subscription { StartsAt = new DateTime(2026, 11, 1, 12, 0, 0) }, Utc(2026, 10, 20), Utc(2026, 11, 20));
        autumn.Intervals.Count.ShouldBe(3, autumn.ToString());
        autumn.Intervals[1].Start.ShouldBe(Utc(2026, 11, 1, 4));
        autumn.Intervals[1].End.ShouldBe(Utc(2026, 11, 2, 5));

        // AsOf keeps the zone: 03:30 UTC on 9 March is still 8 March in New York.
        today.AsOf(Utc(2026, 3, 9, 3, 30)).IsSatisfiedBy(new Subscription { StartsAt = new DateTime(2026, 3, 8, 12, 0, 0) }).ShouldBeTrue();
        today.AsOf(Utc(2026, 3, 9, 4, 0)).IsSatisfiedBy(new Subscription { StartsAt = new DateTime(2026, 3, 8, 12, 0, 0) }).ShouldBeFalse();
    }

    [Fact]
    public void Explore_A_Fine_Resolution_On_A_Long_Window_Should_Finish()
    {
        Stopwatch watch = Stopwatch.StartNew();
        SpecificationTimeline timeline = Active.Timeline(Spring, Utc(2026, 1, 1), Utc(2027, 1, 1), TimeSpan.FromMilliseconds(1));
        watch.Stop();

        timeline.Intervals.Count.ShouldBe(3);
        watch.Elapsed.ShouldBeLessThan(TimeSpan.FromSeconds(30), $"took {watch.Elapsed}");
    }

    // ---- Overflow at the end of the calendar ----
}
