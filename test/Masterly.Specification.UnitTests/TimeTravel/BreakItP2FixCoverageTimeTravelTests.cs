using Shouldly;

namespace Masterly.Specification.UnitTests;

// Covers the collection methods and nested elements sampled since BI-2.19.
public class BreakItP2FixCoverageTimeTravelTests
{
    private sealed class Booking
    {
        public string Name { get; init; } = "";
        public DateTime StartsAt { get; init; }
        public DateTime EndsAt { get; init; }
    }

    private sealed class Room
    {
        public int Minutes { get; init; }
        public DateTime OpensAt { get; init; }
        public DateTime ClosesAt { get; init; }
        public Booking[] Bookings { get; init; } = [];
    }

    private sealed class Building
    {
        public List<Room> Rooms { get; init; } = [];
    }

    private static DateTimeOffset Utc(int year, int month, int day) => new(year, month, day, 0, 0, 0, TimeSpan.Zero);

    private static Booking Short() =>
        new() { Name = "short", StartsAt = new DateTime(2026, 3, 10, 10, 5, 0), EndsAt = new DateTime(2026, 3, 10, 10, 15, 0) };

    [Fact]
    public void Timeline_Should_Find_A_Short_Booking_Through_Array_Exists()
    {
        ISpecification<Room> occupied = Spec.Where<Room>(r =>
            Array.Exists(r.Bookings, b => b.StartsAt <= DateTime.UtcNow && DateTime.UtcNow < b.EndsAt));

        occupied.Timeline(new Room { Bookings = [Short()] }, Utc(2026, 1, 1), Utc(2027, 1, 1))
            .SatisfiedDuration.ShouldBe(TimeSpan.FromMinutes(10));
    }

    [Fact]
    public void Timeline_Should_Find_A_Short_Gap_Through_Array_TrueForAll()
    {
        ISpecification<Room> free = Spec.Where<Room>(r =>
            Array.TrueForAll(r.Bookings, b => !(b.StartsAt <= DateTime.UtcNow && DateTime.UtcNow < b.EndsAt)));

        free.Timeline(new Room { Bookings = [Short()] }, Utc(2026, 1, 1), Utc(2027, 1, 1))
            .SatisfiedDuration.ShouldBe(Utc(2027, 1, 1) - Utc(2026, 1, 1) - TimeSpan.FromMinutes(10));
    }

    [Fact]
    public void Timeline_Should_Sample_A_Comparison_Reading_Both_Nested_Elements()
    {
        ISpecification<Building> occupied = Spec.Where<Building>(x => x.Rooms.Any(r => r.Bookings.Any(b =>
            b.StartsAt <= DateTime.UtcNow && DateTime.UtcNow < b.StartsAt.AddMinutes(r.Minutes))));
        Building building = new() { Rooms = [new Room { Minutes = 10, Bookings = [new Booking { StartsAt = new DateTime(2026, 3, 10, 10, 5, 0) }] }] };

        occupied.Timeline(building, Utc(2026, 1, 1), Utc(2027, 1, 1)).SatisfiedDuration.ShouldBe(TimeSpan.FromMinutes(10));
    }

    [Fact]
    public void Timeline_Should_Sample_A_Comparison_Reading_The_Outer_Element_Inside_The_Inner_Lambda()
    {
        ISpecification<Building> open = Spec.Where<Building>(x => x.Rooms.Any(r => r.Bookings.Any(b =>
            b.Name != "" && r.OpensAt <= DateTime.UtcNow && DateTime.UtcNow < r.ClosesAt)));
        Room room = new()
        {
            OpensAt = new DateTime(2026, 3, 10, 10, 5, 0),
            ClosesAt = new DateTime(2026, 3, 10, 10, 15, 0),
            Bookings = [.. Enumerable.Range(0, 70).Select(i => new Booking { Name = "b" + i })],
        };
        Building building = new() { Rooms = [new Room { Bookings = [.. Enumerable.Range(0, 70).Select(i => new Booking { Name = "x" + i })] }, room] };

        open.Timeline(building, Utc(2026, 1, 1), Utc(2027, 1, 1)).SatisfiedDuration.ShouldBe(TimeSpan.FromMinutes(10));
    }
}
