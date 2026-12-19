namespace Masterly.Specification.EntityFrameworkCore.UnitTests;

// Break-it pass 2, area what-if-fixes: time-travel compositions against SQL.
public sealed class BreakItP2TimeTravelSqlTests : IDisposable
{
    private readonly TestDatabase _database = new();
    private readonly ShopContext _db;

    public BreakItP2TimeTravelSqlTests()
    {
        _db = _database.CreateContext();
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose()
    {
        _db.Dispose();
        _database.Dispose();
    }

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;

        public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;
    }

    private static DateTimeOffset Utc(int year, int month, int day) => new(year, month, day, 0, 0, 0, TimeSpan.Zero);

    private async Task<List<string>> NamesAsync(ISpecification<Customer> specification) =>
        await _db.Customers.WithSpecification(specification).OrderBy(c => c.Id).Select(c => c.Name).ToListAsync(Ct);

    [Fact]
    public async Task Every_Composition_Should_Agree_With_The_Plain_Specification_At_The_Instant_It_Means()
    {
        var clock = new FixedClock(Utc(2025, 12, 1));
        ISpecification<Customer> recent = Temporal<Customer>.For(c => c.JoinedAt, clock).WithinLastDays(365);
        ISpecification<Customer> system = Spec.Where<Customer>(c => c.JoinedAt <= DateTime.UtcNow && c.JoinedAt > DateTime.UtcNow.AddDays(-365));
        TimeSpan d30 = TimeSpan.FromDays(30);
        TimeSpan d90 = TimeSpan.FromDays(90);

        List<Customer> all = await _db.Customers.AsNoTracking().OrderBy(c => c.Id).ToListAsync(Ct);

        // (composition, what it must equal: the plain specification pinned at an instant)
        (string Name, ISpecification<Customer> Spec, ISpecification<Customer> Meaning)[] cases =
        [
            ("shift of shift", recent.Shifted(d30).Shifted(d90), recent.AsOf(Utc(2025, 12, 1) + d30 + d90)),
            ("shift then pin", recent.Shifted(d30).AsOf(Utc(2026, 3, 10)), recent.AsOf(Utc(2026, 3, 10) + d30)),
            ("shift, shift, pin", recent.Shifted(d30).Shifted(d90).AsOf(Utc(2026, 1, 1)), recent.AsOf(Utc(2026, 1, 1) + d30 + d90)),
            ("pin then shift", recent.AsOf(Utc(2026, 3, 10)).Shifted(d90), recent.AsOf(Utc(2026, 3, 10))),
            ("pin then pin", recent.AsOf(Utc(2026, 3, 10)).AsOf(Utc(2020, 1, 1)), recent.AsOf(Utc(2026, 3, 10))),
            ("shift, pin, shift, pin", recent.Shifted(d30).AsOf(Utc(2026, 3, 10)).Shifted(d90).AsOf(Utc(2020, 1, 1)), recent.AsOf(Utc(2026, 3, 10) + d30)),
            ("system shift then pin", system.Shifted(d30).AsOf(Utc(2026, 3, 10)), system.AsOf(Utc(2026, 3, 10) + d30)),
            ("system shift, shift, pin", system.Shifted(d30).Shifted(d90).AsOf(Utc(2026, 1, 1)), system.AsOf(Utc(2026, 1, 1) + d30 + d90)),
            ("system pin then shift", system.AsOf(Utc(2026, 3, 10)).Shifted(d90), system.AsOf(Utc(2026, 3, 10))),
            ("entering pinned", recent.Entering(d90).AsOf(Utc(2026, 1, 1)), recent.AsOf(Utc(2026, 1, 1) + d90).AndNot(recent.AsOf(Utc(2026, 1, 1)))),
            ("leaving pinned", recent.Leaving(d90).AsOf(Utc(2026, 1, 1)), recent.AsOf(Utc(2026, 1, 1)).AndNot(recent.AsOf(Utc(2026, 1, 1) + d90))),
            ("entering of shifted, pinned", recent.Shifted(d30).Entering(d90).AsOf(Utc(2026, 1, 1)), recent.AsOf(Utc(2026, 1, 1) + d30 + d90).AndNot(recent.AsOf(Utc(2026, 1, 1) + d30))),
            ("leaving shifted", recent.Leaving(d90).Shifted(d30), recent.AsOf(Utc(2025, 12, 1) + d30).AndNot(recent.AsOf(Utc(2025, 12, 1) + d30 + d90))),
            ("entering of entering pinned", recent.Entering(d30).Entering(d90).AsOf(Utc(2026, 1, 1)),
                recent.Entering(d30).AsOf(Utc(2026, 1, 1) + d90).AndNot(recent.Entering(d30).AsOf(Utc(2026, 1, 1)))),
        ];

        foreach ((string name, ISpecification<Customer> spec, ISpecification<Customer> meaning) in cases)
        {
            List<string> expected = [.. all.Where(meaning.IsSatisfiedBy).Select(c => c.Name)];
            List<string> inMemory = [.. all.Where(spec.IsSatisfiedBy).Select(c => c.Name)];
            List<string> sql = await NamesAsync(spec);

            inMemory.ShouldBe(expected, name + " (in memory)");
            sql.ShouldBe(expected, name + " (SQL)");
        }
    }
}
