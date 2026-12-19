using Shouldly;

namespace Masterly.Specification.UnitTests;

public class TemporalClockTests
{
    private record Booking(string Name, DateTime StartsAt, DateTimeOffset CreatedAt, DateOnly Day, DateTime? CancelledAt = null);

    private sealed class ManualTimeProvider(DateTimeOffset now) : TimeProvider
    {
        private DateTimeOffset _now = now;

        public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;

        public override DateTimeOffset GetUtcNow() => _now;

        public void Advance(TimeSpan by) => _now = _now.Add(by);
    }

    private static readonly DateTimeOffset Noon = new(2025, 6, 15, 12, 0, 0, TimeSpan.Zero);

    private readonly ManualTimeProvider _clock = new(Noon);

    private readonly IQueryable<Booking> _bookings = new[]
    {
        new Booking("LastYear", new DateTime(2024, 6, 15), Noon.AddDays(-365), new DateOnly(2024, 6, 15)),
        new Booking("Yesterday", new DateTime(2025, 6, 14, 12, 0, 0), Noon.AddDays(-1), new DateOnly(2025, 6, 14)),
        new Booking("ThisMorning", new DateTime(2025, 6, 15, 8, 0, 0), Noon.AddHours(-4), new DateOnly(2025, 6, 15)),
        new Booking("Tonight", new DateTime(2025, 6, 15, 20, 0, 0), Noon.AddHours(8), new DateOnly(2025, 6, 15)),
        new Booking("NextWeek", new DateTime(2025, 6, 22, 12, 0, 0), Noon.AddDays(7), new DateOnly(2025, 6, 22))
    }.AsQueryable();

    private string[] Names(ISpecification<Booking> spec) => _bookings.Where(spec.ToExpression()).Select(b => b.Name).ToArray();

    [Fact]
    public void InThePast_And_InTheFuture_Should_Use_The_Supplied_Clock()
    {
        Names(Temporal<Booking>.For(b => b.StartsAt, _clock).InThePast()).ShouldBe(["LastYear", "Yesterday", "ThisMorning"]);
        Names(Temporal<Booking>.For(b => b.StartsAt, _clock).InTheFuture()).ShouldBe(["Tonight", "NextWeek"]);
    }

    [Fact]
    public void Today_Should_Match_The_Whole_Current_Day()
    {
        Names(Temporal<Booking>.For(b => b.StartsAt, _clock).Today()).ShouldBe(["ThisMorning", "Tonight"]);
    }

    [Fact]
    public void Within_Should_Match_Both_Sides_Of_Now()
    {
        Names(Temporal<Booking>.For(b => b.StartsAt, _clock).Within(TimeSpan.FromHours(10))).ShouldBe(["ThisMorning", "Tonight"]);
    }

    [Fact]
    public void WithinLastDays_And_WithinNextDays_Should_Use_The_Supplied_Clock()
    {
        Names(Temporal<Booking>.For(b => b.StartsAt, _clock).WithinLastDays(2).And(Temporal<Booking>.For(b => b.StartsAt, _clock).InThePast()))
            .ShouldBe(["Yesterday", "ThisMorning"]);
        Names(Temporal<Booking>.For(b => b.StartsAt, _clock).WithinNextDays(3)).ShouldBe(["Tonight"]);
    }

    [Fact]
    public void WithinLast_WithinNext_And_OlderThan_Should_Bound_The_Window()
    {
        TemporalSpecification<Booking> startsAt = Temporal<Booking>.For(b => b.StartsAt, _clock);

        Names(startsAt.WithinLast(TimeSpan.FromHours(6))).ShouldBe(["ThisMorning"]);
        Names(startsAt.WithinNext(TimeSpan.FromDays(10))).ShouldBe(["Tonight", "NextWeek"]);
        Names(startsAt.OlderThan(TimeSpan.FromDays(30))).ShouldBe(["LastYear"]);
    }

    [Fact]
    public void A_Specification_Built_Once_Should_Follow_The_Clock()
    {
        ISpecification<Booking> inThePast = Temporal<Booking>.For(b => b.StartsAt, _clock).InThePast();
        Booking tonight = _bookings.Single(b => b.Name == "Tonight");

        Names(inThePast).ShouldNotContain("Tonight");
        inThePast.IsSatisfiedBy(tonight).ShouldBeFalse();

        _clock.Advance(TimeSpan.FromHours(12));

        Names(inThePast).ShouldContain("Tonight");
        inThePast.IsSatisfiedBy(tonight).ShouldBeTrue();
    }

    [Fact]
    public void DateTimeOffset_Relative_Methods_Should_Use_The_Supplied_Clock()
    {
        DateTimeOffsetSpecification<Booking> createdAt = Temporal<Booking>.For(b => b.CreatedAt, _clock);

        Names(createdAt.InThePast()).ShouldBe(["LastYear", "Yesterday", "ThisMorning"]);
        Names(createdAt.InTheFuture()).ShouldBe(["Tonight", "NextWeek"]);
        Names(createdAt.WithinLast(TimeSpan.FromDays(2))).ShouldBe(["Yesterday", "ThisMorning"]);
        Names(createdAt.WithinNext(TimeSpan.FromDays(1))).ShouldBe(["Tonight"]);
        Names(createdAt.OlderThan(TimeSpan.FromDays(100))).ShouldBe(["LastYear"]);
    }

    [Fact]
    public void DateOnly_Should_Support_Absolute_Comparisons()
    {
        DateOnlySpecification<Booking> day = Temporal<Booking>.For(b => b.Day);

        Names(day.Before(new DateOnly(2025, 6, 14))).ShouldBe(["LastYear"]);
        Names(day.OnOrAfter(new DateOnly(2025, 6, 15))).ShouldBe(["ThisMorning", "Tonight", "NextWeek"]);
        Names(day.On(new DateOnly(2025, 6, 14))).ShouldBe(["Yesterday"]);
        Names(day.Between(new DateOnly(2025, 6, 14), new DateOnly(2025, 6, 15))).ShouldBe(["Yesterday", "ThisMorning", "Tonight"]);
        Names(day.InYear(2024)).ShouldBe(["LastYear"]);
        Names(day.InMonth(2025, 6)).ShouldBe(["Yesterday", "ThisMorning", "Tonight", "NextWeek"]);
    }

    [Fact]
    public void DateOnly_Should_Support_Calendar_And_Relative_Checks()
    {
        DateOnlySpecification<Booking> day = Temporal<Booking>.For(b => b.Day, _clock);

        // 2025-06-14 is a Saturday; 2025-06-15 and 2025-06-22 are Sundays; 2024-06-15 is a Saturday.
        Names(day.OnDayOfWeek(DayOfWeek.Saturday)).ShouldBe(["LastYear", "Yesterday"]);
        Names(day.OnWeekend()).Length.ShouldBe(5);
        Names(day.OnWeekday()).ShouldBeEmpty();
        Names(day.Today()).ShouldBe(["ThisMorning", "Tonight"]);
        Names(day.InThePast()).ShouldBe(["LastYear", "Yesterday"]);
        Names(day.InTheFuture()).ShouldBe(["NextWeek"]);
    }

    [Fact]
    public void Nullable_HasValueAnd_Should_Pass_The_Clock_To_The_Inner_Builder()
    {
        Booking cancelledEarlier = new("Cancelled", Noon.UtcDateTime, Noon, default, Noon.UtcDateTime.AddHours(-1));
        Booking notCancelled = new("Active", Noon.UtcDateTime, Noon, default);

        ISpecification<Booking> spec = Temporal<Booking>.For(b => b.CancelledAt, _clock).HasValueAnd(t => t.InThePast());

        spec.IsSatisfiedBy(cancelledEarlier).ShouldBeTrue();
        spec.IsSatisfiedBy(notCancelled).ShouldBeFalse();
    }

    [Fact]
    public void Default_Clock_Should_Be_The_System_Clock()
    {
        Booking past = new("Past", DateTime.UtcNow.AddMinutes(-5), DateTimeOffset.UtcNow, default);
        Booking future = new("Future", DateTime.UtcNow.AddMinutes(5), DateTimeOffset.UtcNow, default);

        ISpecification<Booking> spec = Temporal<Booking>.For(b => b.StartsAt).InThePast();

        spec.IsSatisfiedBy(past).ShouldBeTrue();
        spec.IsSatisfiedBy(future).ShouldBeFalse();
    }
}
