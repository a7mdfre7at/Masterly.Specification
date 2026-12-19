using Shouldly;

namespace Masterly.Specification.UnitTests;

public class TimeTravelTests
{
    private sealed class Subscription
    {
        public string Name { get; init; } = "";
        public DateTime StartsAt { get; init; }
        public DateTime EndsAt { get; init; }

        public override string ToString() => Name;
    }

    private sealed class FixedClock(DateTimeOffset now, TimeZoneInfo? zone = null) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;

        public override TimeZoneInfo LocalTimeZone => zone ?? TimeZoneInfo.Utc;
    }

    private static DateTimeOffset Utc(int year, int month, int day, int hour = 0, int minute = 0) =>
        new(year, month, day, hour, minute, 0, TimeSpan.Zero);

    // Written by hand against the system clock: the time-travel features move it all the same.
    private static readonly ISpecification<Subscription> Active =
        Spec.Where<Subscription>(s => s.StartsAt <= DateTime.UtcNow && DateTime.UtcNow < s.EndsAt);

    private static readonly Subscription Spring = new()
    {
        Name = "Spring",
        StartsAt = new DateTime(2026, 3, 1),
        EndsAt = new DateTime(2026, 6, 1)
    };

    [Fact]
    public void Timeline_Should_Find_Every_Change_To_The_Tick()
    {
        SpecificationTimeline timeline = Active.Timeline(Spring, Utc(2026, 1, 1), Utc(2027, 1, 1));

        timeline.Intervals.Select(i => (i.Start, i.End, i.IsSatisfied)).ShouldBe(
        [
            (Utc(2026, 1, 1), Utc(2026, 3, 1), false),
            (Utc(2026, 3, 1), Utc(2026, 6, 1), true),
            (Utc(2026, 6, 1), Utc(2027, 1, 1), false),
        ]);
        timeline.Changes.Select(c => c.BecomesSatisfied).ShouldBe([true, false]);
        timeline.SatisfiedDuration.ShouldBe(TimeSpan.FromDays(92));
        timeline.IsSatisfiedAt(Utc(2026, 5, 31, 23, 59)).ShouldBeTrue();
        timeline.IsSatisfiedAt(Utc(2026, 6, 1)).ShouldBeFalse();
        timeline.Intervals[1].ToString().ShouldBe("[2026-03-01T00:00:00.0000000+00:00, 2026-06-01T00:00:00.0000000+00:00) satisfied");
    }

    [Fact]
    public void A_Strict_Comparison_Should_Change_One_Tick_After_Its_Boundary()
    {
        var clock = new FixedClock(Utc(2026, 1, 1));
        ISpecification<Subscription> veteran = Temporal<Subscription>.For(s => s.StartsAt, clock).OlderThan(TimeSpan.FromDays(365));

        TimeChange change = veteran.NextChange(new Subscription { StartsAt = new DateTime(2025, 6, 1) }, TimeSpan.FromDays(365)).ShouldNotBeNull();

        change.At.ShouldBe(Utc(2026, 6, 1).AddTicks(1));
        change.BecomesSatisfied.ShouldBeTrue();
        change.ToString().ShouldBe("2026-06-01T00:00:00.0000001+00:00: becomes satisfied");
    }

    [Fact]
    public void A_Window_Much_Shorter_Than_The_Sampling_Step_Should_Still_Be_Found()
    {
        // Ten minutes inside a year sampled about once an hour.
        var clock = new FixedClock(Utc(2026, 1, 1));
        ISpecification<Subscription> aroundStart = Temporal<Subscription>.For(s => s.StartsAt, clock).Within(TimeSpan.FromMinutes(5));
        Subscription subscription = new() { StartsAt = new DateTime(2026, 7, 15, 12, 0, 0) };

        SpecificationTimeline timeline = aroundStart.Timeline(subscription, Utc(2026, 1, 1), Utc(2027, 1, 1));

        TimelineInterval window = timeline.SatisfiedIntervals.ShouldHaveSingleItem();
        window.Start.ShouldBe(Utc(2026, 7, 15, 11, 55));
        window.End.ShouldBe(Utc(2026, 7, 15, 12, 5).AddTicks(1));
    }

    [Fact]
    public void Recurring_Conditions_Should_Produce_Recurring_Intervals()
    {
        ISpecification<Subscription> businessHours = Spec.Where<Subscription>(_ => DateTime.UtcNow.Hour >= 9 && DateTime.UtcNow.Hour < 17);

        SpecificationTimeline timeline = businessHours.Timeline(Spring, Utc(2026, 3, 2), Utc(2026, 3, 5));

        timeline.SatisfiedIntervals.Select(i => (i.Start, i.End)).ShouldBe(
        [
            (Utc(2026, 3, 2, 9), Utc(2026, 3, 2, 17)),
            (Utc(2026, 3, 3, 9), Utc(2026, 3, 3, 17)),
            (Utc(2026, 3, 4, 9), Utc(2026, 3, 4, 17)),
        ]);
        timeline.SatisfiedDuration.ShouldBe(TimeSpan.FromHours(24));
    }

    [Fact]
    public void Local_Dates_Should_Follow_The_Time_Zone_Of_The_Clock()
    {
        TimeZoneInfo amman = TimeZoneInfo.CreateCustomTimeZone("UTC+3", TimeSpan.FromHours(3), "UTC+3", "UTC+3");
        var clock = new FixedClock(Utc(2026, 3, 8), amman);
        ISpecification<Subscription> startsToday = Temporal<Subscription>.For(s => s.StartsAt, clock).Today();

        SpecificationTimeline timeline = startsToday.Timeline(new Subscription { StartsAt = new DateTime(2026, 3, 10) }, Utc(2026, 3, 8), Utc(2026, 3, 12));

        // The local day of 10 March runs from 21:00 UTC on the 9th to 21:00 UTC on the 10th.
        TimelineInterval day = timeline.SatisfiedIntervals.ShouldHaveSingleItem();
        day.Start.ShouldBe(Utc(2026, 3, 9, 21));
        day.End.ShouldBe(Utc(2026, 3, 10, 21));
    }

    [Fact]
    public void AsOf_Should_Evaluate_At_A_Fixed_Instant()
    {
        Subscription[] subscriptions =
        [
            Spring,
            new() { Name = "Summer", StartsAt = new DateTime(2026, 6, 1), EndsAt = new DateTime(2026, 9, 1) },
            new() { Name = "Winter", StartsAt = new DateTime(2025, 12, 1), EndsAt = new DateTime(2026, 3, 1) },
        ];

        string[] Names(ISpecification<Subscription> s) => [.. subscriptions.AsQueryable().Where(s.ToExpression()).Select(x => x.Name)];

        Names(Active.AsOf(Utc(2026, 2, 1))).ShouldBe(["Winter"]);
        Names(Active.AsOf(Utc(2026, 3, 1))).ShouldBe(["Spring"]);
        Names(Active.AsOf(Utc(2026, 7, 4))).ShouldBe(["Summer"]);
        Active.AsOf(Utc(2026, 4, 1)).IsSatisfiedBy(Spring).ShouldBeTrue();
    }

    [Fact]
    public void Entering_And_Leaving_Should_Come_From_The_Same_Rule()
    {
        var clock = new FixedClock(Utc(2026, 5, 28));
        ISpecification<Subscription> started = Temporal<Subscription>.For(s => s.StartsAt, clock).InThePast();
        ISpecification<Subscription> running = started.And(Temporal<Subscription>.For(s => s.EndsAt, clock).InTheFuture());

        Subscription[] subscriptions =
        [
            Spring,                                                                                       // ends 1 June
            new() { Name = "Summer", StartsAt = new DateTime(2026, 6, 1), EndsAt = new DateTime(2026, 9, 1) },
            new() { Name = "Long", StartsAt = new DateTime(2026, 1, 1), EndsAt = new DateTime(2026, 12, 1) },
            new() { Name = "Later", StartsAt = new DateTime(2026, 8, 1), EndsAt = new DateTime(2026, 9, 1) },
        ];

        string[] Names(ISpecification<Subscription> s) => [.. subscriptions.Where(s.IsSatisfiedBy).Select(x => x.Name)];

        Names(running).ShouldBe(["Spring", "Long"]);
        Names(running.Shifted(TimeSpan.FromDays(7))).ShouldBe(["Summer", "Long"]);
        Names(running.Leaving(TimeSpan.FromDays(7))).ShouldBe(["Spring"]);
        Names(running.Entering(TimeSpan.FromDays(7))).ShouldBe(["Summer"]);
        Names(running.Shifted(TimeSpan.FromDays(-120))).ShouldBe(["Long"]);   // as of 28 January
    }

    [Fact]
    public void UpcomingChanges_Should_List_Items_Soonest_First()
    {
        var clock = new FixedClock(Utc(2026, 5, 28));
        ISpecification<Subscription> running = Temporal<Subscription>.For(s => s.StartsAt, clock).InThePast()
            .And(Temporal<Subscription>.For(s => s.EndsAt, clock).InTheFuture());

        Subscription[] subscriptions =
        [
            new() { Name = "Later", StartsAt = new DateTime(2026, 8, 1), EndsAt = new DateTime(2026, 9, 1) },
            Spring,
            new() { Name = "Summer", StartsAt = new DateTime(2026, 6, 1), EndsAt = new DateTime(2026, 9, 1) },
        ];

        IReadOnlyList<UpcomingChange<Subscription>> upcoming = subscriptions.UpcomingChanges(running, TimeSpan.FromDays(30));

        upcoming.Select(u => u.ToString()).ShouldBe(
        [
            "Spring: 2026-06-01T00:00:00.0000000+00:00: stops being satisfied",
            "Summer: 2026-06-01T00:00:00.0000001+00:00: becomes satisfied",
        ]);
    }

    [Fact]
    public void A_Specification_That_Ignores_Time_Should_Have_A_Flat_Timeline()
    {
        ISpecification<Subscription> named = Spec.Where<Subscription>(s => s.Name == "Spring");

        named.IsTimeDependent.ShouldBeFalse();
        Active.IsTimeDependent.ShouldBeTrue();
        named.AsOf(Utc(2000, 1, 1)).IsSatisfiedBy(Spring).ShouldBeTrue();
        named.Timeline(Spring, Utc(2026, 1, 1), Utc(2027, 1, 1)).IsAlwaysSatisfied.ShouldBeTrue();
        named.NextChange(Spring, TimeSpan.FromDays(3650)).ShouldBeNull();
    }

    [Fact]
    public void The_Timeline_Should_Agree_With_AsOf_At_Random_Instants()
    {
        var random = new Random(20261120);
        var clock = new FixedClock(Utc(2026, 1, 1));
        ISpecification<Subscription> rule = Active
            .Or(Temporal<Subscription>.For(s => s.EndsAt, clock).WithinNext(TimeSpan.FromDays(10)))
            .AndNot(Spec.Where<Subscription>(s => DateTime.UtcNow.DayOfWeek == DayOfWeek.Sunday));

        for (int i = 0; i < 40; i++)
        {
            DateTime start = new DateTime(2026, 1, 1).AddMinutes(random.Next(0, 365 * 24 * 60));
            Subscription subscription = new() { StartsAt = start, EndsAt = start.AddMinutes(random.Next(1, 60 * 24 * 90)) };
            SpecificationTimeline timeline = rule.Timeline(subscription, Utc(2026, 1, 1), Utc(2027, 1, 1));

            for (int j = 0; j < 50; j++)
            {
                DateTimeOffset instant = Utc(2026, 1, 1).AddTicks((long)(random.NextDouble() * TimeSpan.FromDays(365).Ticks));
                timeline.IsSatisfiedAt(instant).ShouldBe(rule.AsOf(instant).IsSatisfiedBy(subscription), $"{subscription.StartsAt:O} at {instant:O}");
            }

            foreach (TimeChange change in timeline.Changes)
            {
                rule.AsOf(change.At).IsSatisfiedBy(subscription).ShouldBe(change.BecomesSatisfied);
                rule.AsOf(change.At.AddTicks(-1)).IsSatisfiedBy(subscription).ShouldBe(!change.BecomesSatisfied);
            }
        }
    }

    [Fact]
    public void Arguments_Should_Be_Validated()
    {
        Should.Throw<ArgumentException>(() => Active.Timeline(Spring, Utc(2026, 2, 1), Utc(2026, 1, 1)));
        Should.Throw<ArgumentOutOfRangeException>(() => Active.Entering(TimeSpan.Zero));
        Should.Throw<ArgumentOutOfRangeException>(() => Active.NextChange(Spring, TimeSpan.FromDays(-1)));
        Should.Throw<ArgumentNullException>(() => ((ISpecification<Subscription>)null!).AsOf(Utc(2026, 1, 1)));
        Should.Throw<ArgumentNullException>(() => ((IEnumerable<Subscription>)null!).UpcomingChanges(Active, TimeSpan.FromDays(1)));
    }
}
