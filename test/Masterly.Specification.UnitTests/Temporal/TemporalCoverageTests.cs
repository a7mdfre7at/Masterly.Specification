using Shouldly;

namespace Masterly.Specification.UnitTests;

public class TemporalCoverageTests
{
    private sealed record Event(string Name, DateTime At, DateTime? EndedAt, DateTimeOffset Stamp, DateOnly Day);

    private sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
    {
        public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;

        public override DateTimeOffset GetUtcNow() => now;
    }

    private static readonly DateTimeOffset Noon = new(2025, 6, 15, 12, 0, 0, TimeSpan.Zero);

    private static readonly FixedTimeProvider Clock = new(Noon);

    private static readonly Event[] Events =
    [
        new("Early", new DateTime(2025, 6, 1), null, new DateTimeOffset(2025, 6, 1, 0, 0, 0, TimeSpan.Zero), new DateOnly(2025, 6, 1)),
        new("Recent", new DateTime(2025, 6, 15, 10, 0, 0), new DateTime(2025, 6, 15), Noon.AddHours(-2), new DateOnly(2025, 6, 14)),
        new("Soon", new DateTime(2025, 6, 15, 14, 0, 0), null, Noon.AddHours(2), new DateOnly(2025, 6, 16)),
        new("Late", new DateTime(2025, 7, 1), null, new DateTimeOffset(2025, 7, 1, 0, 0, 0, TimeSpan.Zero), new DateOnly(2025, 7, 1))
    ];

    private static string[] Names(ISpecification<Event> spec)
    {
        string[] queried = Events.AsQueryable().Where(spec.ToExpression()).Select(e => e.Name).ToArray();
        Events.Where(spec.IsSatisfiedBy).Select(e => e.Name).ToArray().ShouldBe(queried);
        return queried;
    }

    [Fact]
    public void Builders_Should_Reject_A_Null_Selector()
    {
        Should.Throw<ArgumentNullException>(() => new TemporalSpecification<Event>(null!)).ParamName.ShouldBe("propertySelector");
        Should.Throw<ArgumentNullException>(() => new NullableTemporalSpecification<Event>(null!)).ParamName.ShouldBe("propertySelector");
        Should.Throw<ArgumentNullException>(() => new DateTimeOffsetSpecification<Event>(null!)).ParamName.ShouldBe("propertySelector");
        Should.Throw<ArgumentNullException>(() => new DateOnlySpecification<Event>(null!)).ParamName.ShouldBe("propertySelector");
    }

    // ---- DateTimeOffset ----

    [Fact]
    public void DateTimeOffset_Before_And_After_Should_Exclude_The_Instant_Itself()
    {
        DateTimeOffsetSpecification<Event> stamp = Temporal<Event>.For(e => e.Stamp);

        Names(stamp.Before(Noon.AddHours(-2))).ShouldBe(["Early"]);
        Names(stamp.After(Noon.AddHours(-2))).ShouldBe(["Soon", "Late"]);
        Names(stamp.Before(Noon)).ShouldBe(["Early", "Recent"]);
        Names(stamp.After(Noon)).ShouldBe(["Soon", "Late"]);
    }

    [Fact]
    public void DateTimeOffset_Between_Should_Include_Both_Bounds()
    {
        DateTimeOffsetSpecification<Event> stamp = Temporal<Event>.For(e => e.Stamp);

        Names(stamp.Between(Noon.AddHours(-2), Noon.AddHours(2))).ShouldBe(["Recent", "Soon"]);
        Names(stamp.Between(Noon.AddHours(-1), Noon.AddHours(1))).ShouldBeEmpty();
    }

    [Fact]
    public void DateTimeOffset_Comparisons_Should_Respect_The_Offset()
    {
        DateTimeOffsetSpecification<Event> stamp = new(e => e.Stamp);

        // 11:30 at +02:00 is 09:30 UTC, so "Recent" (10:00 UTC) comes after it although 10:00 < 11:30 on the clock.
        DateTimeOffset nineThirtyUtc = new(2025, 6, 15, 11, 30, 0, TimeSpan.FromHours(2));

        Names(stamp.Before(nineThirtyUtc)).ShouldBe(["Early"]);
        Names(stamp.After(nineThirtyUtc)).ShouldBe(["Recent", "Soon", "Late"]);
    }

    [Fact]
    public void DateTimeOffset_Relative_Methods_Should_Use_The_Supplied_Clock()
    {
        DateTimeOffsetSpecification<Event> stamp = Temporal<Event>.For(e => e.Stamp, Clock);

        Names(stamp.InThePast()).ShouldBe(["Early", "Recent"]);
        Names(stamp.InTheFuture()).ShouldBe(["Soon", "Late"]);
        Names(stamp.WithinLast(TimeSpan.FromHours(3))).ShouldBe(["Recent"]);
        Names(stamp.WithinLast(TimeSpan.FromDays(30))).ShouldBe(["Early", "Recent"]);
        Names(stamp.WithinNext(TimeSpan.FromHours(3))).ShouldBe(["Soon"]);
        Names(stamp.WithinNext(TimeSpan.FromDays(30))).ShouldBe(["Soon", "Late"]);
        Names(stamp.OlderThan(TimeSpan.FromHours(1))).ShouldBe(["Early", "Recent"]);
        Names(stamp.OlderThan(TimeSpan.FromDays(1))).ShouldBe(["Early"]);
    }

    [Fact]
    public void DateTimeOffset_Without_A_Provider_Should_Read_The_System_Clock()
    {
        DateTimeOffsetSpecification<Event> stamp = Temporal<Event>.For(e => e.Stamp);
        Event past = Events[0] with { Stamp = DateTimeOffset.UtcNow.AddDays(-1) };
        Event future = Events[0] with { Stamp = DateTimeOffset.UtcNow.AddDays(1) };

        stamp.InThePast().IsSatisfiedBy(past).ShouldBeTrue();
        stamp.InThePast().IsSatisfiedBy(future).ShouldBeFalse();
        stamp.InTheFuture().IsSatisfiedBy(future).ShouldBeTrue();
    }

    // ---- DateOnly ----

    [Fact]
    public void DateOnly_Before_After_And_On_Should_Compare_Dates()
    {
        DateOnlySpecification<Event> day = Temporal<Event>.For(e => e.Day);
        DateOnly fifteenth = new(2025, 6, 15);

        Names(day.Before(fifteenth)).ShouldBe(["Early", "Recent"]);
        Names(day.After(fifteenth)).ShouldBe(["Soon", "Late"]);
        Names(day.On(new DateOnly(2025, 6, 16))).ShouldBe(["Soon"]);
        Names(day.On(fifteenth)).ShouldBeEmpty();
        Names(day.After(new DateOnly(2025, 6, 16))).ShouldBe(["Late"]);
    }

    [Fact]
    public void DateOnly_Relative_Methods_Should_Use_The_Supplied_Clock()
    {
        DateOnlySpecification<Event> day = Temporal<Event>.For(e => e.Day, Clock);
        Event today = Events[0] with { Name = "Today", Day = new DateOnly(2025, 6, 15) };

        Names(day.InThePast()).ShouldBe(["Early", "Recent"]);
        Names(day.InTheFuture()).ShouldBe(["Soon", "Late"]);
        day.Today().IsSatisfiedBy(today).ShouldBeTrue();
        Names(day.Today()).ShouldBeEmpty();
    }

    // ---- DateTime (TemporalSpecification) ----

    [Fact]
    public void DateTime_Relative_Methods_Should_Build_A_Fresh_Specification_On_Every_Call()
    {
        TemporalSpecification<Event> at = Temporal<Event>.For(e => e.At, Clock);

        // Each call builds an independent specification; the second must behave like the first.
        for (int i = 0; i < 2; i++)
        {
            Names(at.Today()).ShouldBe(["Recent", "Soon"]);
            Names(at.WithinNext(TimeSpan.FromHours(3))).ShouldBe(["Soon"]);
            Names(at.OlderThan(TimeSpan.FromHours(1))).ShouldBe(["Early", "Recent"]);
            Names(at.OlderThan(TimeSpan.FromDays(1))).ShouldBe(["Early"]);
        }
    }

    [Fact]
    public void DateTimeOffset_And_DateOnly_Should_Build_A_Fresh_Specification_On_Every_Call()
    {
        DateTimeOffsetSpecification<Event> stamp = Temporal<Event>.For(e => e.Stamp, Clock);
        DateOnlySpecification<Event> day = Temporal<Event>.For(e => e.Day, Clock);

        for (int i = 0; i < 2; i++)
        {
            Names(stamp.WithinLast(TimeSpan.FromHours(3))).ShouldBe(["Recent"]);
            Names(stamp.WithinNext(TimeSpan.FromHours(3))).ShouldBe(["Soon"]);
            Names(stamp.OlderThan(TimeSpan.FromDays(1))).ShouldBe(["Early"]);
            Names(day.Before(new DateOnly(2025, 6, 15))).ShouldBe(["Early", "Recent"]);
            Names(day.After(new DateOnly(2025, 6, 15))).ShouldBe(["Soon", "Late"]);
            Names(day.On(new DateOnly(2025, 7, 1))).ShouldBe(["Late"]);
        }
    }

    [Fact]
    public void Nullable_DateTime_Should_Exclude_Missing_Values()
    {
        NullableTemporalSpecification<Event> ended = Temporal<Event>.For(e => e.EndedAt);

        Names(ended.HasValue()).ShouldBe(["Recent"]);
    }
}
