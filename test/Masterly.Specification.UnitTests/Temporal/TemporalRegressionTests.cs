using Shouldly;

namespace Masterly.Specification.UnitTests;

public class TemporalRegressionTests
{
    private sealed record Event(string Name, DateTime At);

    private sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
    {
        public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;

        public override DateTimeOffset GetUtcNow() => now;
    }

    [Fact]
    public void InYear_Should_Include_The_Last_Tick_Of_The_Year()
    {
        DateTime lastTick = new DateTime(2025, 1, 1).AddTicks(-1);
        ISpecification<Event> in2024 = Temporal<Event>.For(e => e.At).InYear(2024);

        in2024.IsSatisfiedBy(new Event("last", lastTick)).ShouldBeTrue();
        in2024.IsSatisfiedBy(new Event("first", new DateTime(2024, 1, 1))).ShouldBeTrue();
        in2024.IsSatisfiedBy(new Event("next", new DateTime(2025, 1, 1))).ShouldBeFalse();
        in2024.IsSatisfiedBy(new Event("before", new DateTime(2024, 1, 1).AddTicks(-1))).ShouldBeFalse();
    }

    [Fact]
    public void WithinLastDays_Should_Exclude_Future_Dates()
    {
        DateTimeOffset now = new(2025, 6, 15, 12, 0, 0, TimeSpan.Zero);
        ISpecification<Event> lastWeek = Temporal<Event>.For(e => e.At, new FixedTimeProvider(now)).WithinLastDays(7);

        lastWeek.IsSatisfiedBy(new Event("yesterday", now.UtcDateTime.AddDays(-1))).ShouldBeTrue();
        lastWeek.IsSatisfiedBy(new Event("now", now.UtcDateTime)).ShouldBeTrue();
        lastWeek.IsSatisfiedBy(new Event("tomorrow", now.UtcDateTime.AddDays(1))).ShouldBeFalse();
        lastWeek.IsSatisfiedBy(new Event("long ago", now.UtcDateTime.AddDays(-8))).ShouldBeFalse();
    }

    [Fact]
    public void DateTimeOffsetSpecification_Should_Not_Offer_A_Constructor_That_Only_Throws()
    {
        typeof(DateTimeOffsetSpecification<Event>).GetConstructors()
            .ShouldAllBe(c => c.GetParameters()[0].ParameterType != typeof(Event));
    }
}
