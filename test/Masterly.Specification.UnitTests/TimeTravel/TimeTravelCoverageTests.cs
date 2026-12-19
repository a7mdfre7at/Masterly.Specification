using Shouldly;

namespace Masterly.Specification.UnitTests;

public class TimeTravelCoverageTests
{
    private sealed class Item
    {
        public string? Name { get; init; }
        public DateTime At { get; init; }
        public DateTimeOffset Stamp { get; init; }

        public override string ToString() => Name ?? "?";
    }

    private sealed class Shelf
    {
        public List<Item>? Items { get; init; }
    }

    private sealed class FixedClock(DateTimeOffset now, TimeZoneInfo? zone = null) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;

        public override TimeZoneInfo LocalTimeZone => zone ?? TimeZoneInfo.Utc;
    }

    private static DateTimeOffset Utc(int year, int month, int day, int hour = 0) => new(year, month, day, hour, 0, 0, TimeSpan.Zero);

    private static readonly Item Sample = new() { Name = "sample" };

    [Fact]
    public void Every_System_Clock_Reading_Should_Travel()
    {
        DateTimeOffset instant = new(2026, 7, 4, 15, 30, 45, TimeSpan.Zero);
        DateTimeOffset local = TimeZoneInfo.ConvertTime(instant, TimeZoneInfo.Local);
        DateTime localTime = local.DateTime;
        DateTime localDate = local.Date;

        Spec.Where<Item>(_ => DateTimeOffset.UtcNow == instant).AsOf(instant).IsSatisfiedBy(Sample).ShouldBeTrue();
        Spec.Where<Item>(_ => DateTimeOffset.UtcNow == instant).AsOf(instant.AddTicks(1)).IsSatisfiedBy(Sample).ShouldBeFalse();
        Spec.Where<Item>(_ => DateTimeOffset.Now == instant).AsOf(instant).IsSatisfiedBy(Sample).ShouldBeTrue();
        Spec.Where<Item>(_ => DateTime.UtcNow == instant.UtcDateTime).AsOf(instant).IsSatisfiedBy(Sample).ShouldBeTrue();
        Spec.Where<Item>(_ => DateTime.Now == localTime).AsOf(instant).IsSatisfiedBy(Sample).ShouldBeTrue();
        Spec.Where<Item>(_ => DateTime.Today == localDate).AsOf(instant).IsSatisfiedBy(Sample).ShouldBeTrue();
    }

    [Fact]
    public void Other_Static_Members_Should_Not_Count_As_Clocks()
    {
        Spec.Where<Item>(i => i.At < DateTime.MaxValue).IsTimeDependent.ShouldBeFalse();
        Spec.Where<Item>(i => i.Stamp > DateTimeOffset.MinValue).IsTimeDependent.ShouldBeFalse();
        Spec.Where<Item>(i => i.Name != string.Empty).IsTimeDependent.ShouldBeFalse();
        Spec.Where<Item>(i => i.At < DateTime.Now).IsTimeDependent.ShouldBeTrue();
    }

    [Fact]
    public void Shifted_Should_Keep_The_Time_Zone_Of_The_Clock()
    {
        // 22:00 UTC on 9 March is already 01:00 on 10 March at UTC+3.
        TimeZoneInfo plusThree = TimeZoneInfo.CreateCustomTimeZone("UTC+3", TimeSpan.FromHours(3), "UTC+3", "UTC+3");
        var clock = new FixedClock(Utc(2026, 3, 9, 22), plusThree);
        ISpecification<Item> today = Temporal<Item>.For(i => i.At, clock).Today();
        Item eleventh = new() { At = new DateTime(2026, 3, 11, 12, 0, 0) };

        today.IsSatisfiedBy(eleventh).ShouldBeFalse();
        today.Shifted(TimeSpan.FromDays(1)).IsSatisfiedBy(eleventh).ShouldBeTrue();
        today.Shifted(TimeSpan.FromHours(1)).IsSatisfiedBy(eleventh).ShouldBeFalse();
    }

    [Fact]
    public void Boolean_Calls_That_Read_The_Clock_Should_Be_Followed()
    {
        ISpecification<Item> leapYear = Spec.Where<Item>(_ => DateTime.IsLeapYear(DateTime.UtcNow.AddDays(0).Year));

        SpecificationTimeline timeline = leapYear.Timeline(Sample, Utc(2027, 6, 1), Utc(2029, 6, 1));

        timeline.SatisfiedIntervals.Select(i => (i.Start, i.End)).ShouldBe([(Utc(2028, 1, 1), Utc(2029, 1, 1))]);
    }

    [Fact]
    public void A_Specification_That_Throws_Should_Never_Be_Satisfied()
    {
        ISpecification<Item> named = Spec.Where<Item>(i => i.Name!.Length > 0 && DateTime.UtcNow > i.At);

        SpecificationTimeline timeline = named.Timeline(new Item(), Utc(2026, 1, 1), Utc(2026, 2, 1));

        timeline.IsNeverSatisfied.ShouldBeTrue();
        timeline.IsAlwaysSatisfied.ShouldBeFalse();
        timeline.Changes.ShouldBeEmpty();
        timeline.SatisfiedDuration.ShouldBe(TimeSpan.Zero);
    }

    [Fact]
    public void The_Resolution_Should_Decide_What_Can_Be_Seen()
    {
        ISpecification<Item> businessHours = Spec.Where<Item>(_ => DateTime.UtcNow.Hour >= 9 && DateTime.UtcNow.Hour < 17);

        // Sampled only at midnight, every condition looks constant: the documented blind spot.
        businessHours.Timeline(Sample, Utc(2026, 3, 2), Utc(2026, 3, 5), TimeSpan.FromDays(1)).IsNeverSatisfied.ShouldBeTrue();
        businessHours.Timeline(Sample, Utc(2026, 3, 2), Utc(2026, 3, 5), TimeSpan.FromMinutes(30)).SatisfiedIntervals.Count().ShouldBe(3);

        Should.Throw<ArgumentOutOfRangeException>(() => businessHours.Timeline(Sample, Utc(2026, 3, 2), Utc(2026, 3, 5), TimeSpan.Zero))
            .ParamName.ShouldBe("resolution");
    }

    [Fact]
    public void Timeline_Accessors_Should_Describe_The_Intervals()
    {
        ISpecification<Item> afterNoon = Spec.Where<Item>(_ => DateTime.UtcNow >= new DateTime(2026, 1, 1, 12, 0, 0));

        SpecificationTimeline timeline = afterNoon.Timeline(Sample, Utc(2026, 1, 1), Utc(2026, 1, 2));

        timeline.From.ShouldBe(Utc(2026, 1, 1));
        timeline.To.ShouldBe(Utc(2026, 1, 2));
        timeline.IsAlwaysSatisfied.ShouldBeFalse();
        timeline.IsNeverSatisfied.ShouldBeFalse();
        timeline.Intervals[0].Duration.ShouldBe(TimeSpan.FromHours(12));
        timeline.IsSatisfiedAt(Utc(2026, 1, 1, 11)).ShouldBeFalse();
        timeline.IsSatisfiedAt(Utc(2026, 1, 1, 23)).ShouldBeTrue();
        timeline.ToString().ShouldBe(
            "[2026-01-01T00:00:00.0000000+00:00, 2026-01-01T12:00:00.0000000+00:00) not satisfied" + Environment.NewLine +
            "[2026-01-01T12:00:00.0000000+00:00, 2026-01-02T00:00:00.0000000+00:00) satisfied");
        timeline.Changes.Single().ToString().ShouldBe("2026-01-01T12:00:00.0000000+00:00: becomes satisfied");

        Should.Throw<ArgumentOutOfRangeException>(() => timeline.IsSatisfiedAt(Utc(2025, 12, 31))).ParamName.ShouldBe("instant");
        Should.Throw<ArgumentOutOfRangeException>(() => timeline.IsSatisfiedAt(Utc(2026, 1, 2)));
    }

    [Fact]
    public void Times_Should_Be_Reported_In_The_Offset_Of_The_Window()
    {
        ISpecification<Item> afterNoon = Spec.Where<Item>(_ => DateTime.UtcNow >= new DateTime(2026, 1, 1, 12, 0, 0));
        TimeSpan offset = TimeSpan.FromHours(2);

        TimeChange change = afterNoon.Timeline(Sample, new DateTimeOffset(2026, 1, 1, 0, 0, 0, offset), new DateTimeOffset(2026, 1, 2, 0, 0, 0, offset)).Changes.Single();

        change.At.Offset.ShouldBe(offset);
        change.At.ShouldBe(Utc(2026, 1, 1, 12));
    }

    [Fact]
    public void NextChange_Should_Use_The_Given_Clock_And_Report_No_Change()
    {
        ISpecification<Item> started = Spec.Where<Item>(i => i.At <= DateTime.UtcNow);
        Item item = new() { At = new DateTime(2026, 5, 1) };

        started.NextChange(item, TimeSpan.FromDays(60), new FixedClock(Utc(2026, 4, 1)))!.At.ShouldBe(Utc(2026, 5, 1));
        started.NextChange(item, TimeSpan.FromDays(10), new FixedClock(Utc(2026, 4, 1))).ShouldBeNull();
        started.NextChange(item, TimeSpan.FromDays(10), new FixedClock(Utc(2026, 6, 1))).ShouldBeNull();
    }

    [Fact]
    public void A_Collection_That_Cannot_Be_Read_Should_Have_No_Elements_To_Sample()
    {
        ISpecification<Shelf> stocked = Spec.Where<Shelf>(s => s.Items != null && s.Items.Any(i => i.At <= DateTime.UtcNow));

        stocked.Timeline(new Shelf(), Utc(2026, 1, 1), Utc(2027, 1, 1)).IsNeverSatisfied.ShouldBeTrue();
    }

    [Fact]
    public void A_Collection_Computed_By_Another_Lambda_Should_Still_Be_Sampled_As_A_Whole()
    {
        ISpecification<Shelf> started = Spec.Where<Shelf>(s => s.Items!.Select(i => i.At).Any(at => at <= DateTime.UtcNow));
        Shelf shelf = new() { Items = [new Item { At = new DateTime(2026, 3, 1) }] };

        started.Timeline(shelf, Utc(2026, 1, 1), Utc(2027, 1, 1)).Changes.Single().At.ShouldBe(Utc(2026, 3, 1));
    }

    [Fact]
    public void Null_Objects_Should_Be_Rejected_Or_Skipped()
    {
        ISpecification<Item> started = Spec.Where<Item>(i => i.At <= DateTime.UtcNow);

        Should.Throw<ArgumentNullException>(() => started.Timeline(null!, Utc(2026, 1, 1), Utc(2026, 2, 1))).ParamName.ShouldBe("obj");
        Should.Throw<ArgumentNullException>(() => started.NextChange(null!, TimeSpan.FromDays(1))).ParamName.ShouldBe("obj");
        Should.Throw<ArgumentNullException>(() => Array.Empty<Item>().UpcomingChanges(null!, TimeSpan.FromDays(1)));
        Should.Throw<ArgumentOutOfRangeException>(() => started.Leaving(TimeSpan.FromDays(-1)));
        Should.Throw<ArgumentNullException>(() => ((ISpecification<Item>)null!).Shifted(TimeSpan.FromDays(1)));
        Should.Throw<ArgumentNullException>(() => ((ISpecification<Item>)null!).IsTimeDependent);

        Item?[] items = [null, new Item { Name = "May", At = new DateTime(2026, 5, 1) }];
        items.UpcomingChanges(started!, TimeSpan.FromDays(60), new FixedClock(Utc(2026, 4, 1)))
            .Select(u => u.ToString()).ShouldBe(["May: 2026-05-01T00:00:00.0000000+00:00: becomes satisfied"]);
    }
}
