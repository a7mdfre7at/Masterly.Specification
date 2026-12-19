using System.Linq.Expressions;

namespace Masterly.Specification.EntityFrameworkCore.UnitTests;

/// <summary>
/// Runs the core library's specifications against a real database, to prove that what they
/// compose into is SQL and not something the provider has to evaluate in memory.
/// </summary>
public sealed class SpecificationTranslationTests : IDisposable
{
    private readonly TestDatabase _database = new();
    private readonly ShopContext _db;

    public SpecificationTranslationTests()
    {
        _db = _database.CreateContext();
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose()
    {
        _db.Dispose();
        _database.Dispose();
    }

    private sealed class AdultSpecification : Specification<Customer>
    {
        public override Expression<Func<Customer, bool>> ToExpression() => c => c.Age >= 18;
    }

    private sealed class GoldSpecification : Specification<Customer>
    {
        public override Expression<Func<Customer, bool>> ToExpression() => c => c.Tier == Tier.Gold;
    }

    private sealed class CustomersWithId(int[] ids) : Specification<Customer>
    {
        public override Expression<Func<Customer, bool>> ToExpression() => c => ids.Contains(c.Id);
    }

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;

        public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;
    }

    private async Task<List<string>> NamesAsync(ISpecification<Customer> specification) =>
        await _db.Customers.WithSpecification(specification).OrderBy(c => c.Id).Select(c => c.Name).ToListAsync(Ct);

    [Fact]
    public async Task Operators_Should_Translate()
    {
        var adult = new AdultSpecification();
        var gold = new GoldSpecification();

        (await NamesAsync(adult & gold)).ShouldBe(["Alice", "Carol", "Eve"]);
        (await NamesAsync(adult & !gold)).ShouldBe(["100% Dave"]);
        (await NamesAsync(!adult | gold)).ShouldBe(["Alice", "Bob", "Carol", "Eve"]);
        (await NamesAsync(adult ^ gold)).ShouldBe(["100% Dave"]);
    }

    [Fact]
    public async Task Logical_Combinators_Should_Translate()
    {
        ISpecification<Customer> adult = new AdultSpecification();
        ISpecification<Customer> gold = new GoldSpecification();

        (await NamesAsync(gold.Implies(Spec.Where<Customer>(c => c.IsActive)))).ShouldBe(["Alice", "Bob", "100% Dave", "Eve"]);
        (await NamesAsync(adult.Iff(gold))).ShouldBe(["Alice", "Bob", "Carol", "Eve"]);
        (await NamesAsync(adult.Nand(gold))).ShouldBe(["Bob", "100% Dave"]);
        (await NamesAsync(adult.Nor(gold))).ShouldBe(["Bob"]);
    }

    [Fact]
    public async Task Counting_Composites_Should_Translate()
    {
        ISpecification<Customer>[] criteria =
        [
            new AdultSpecification(),
            new GoldSpecification(),
            Spec.Where<Customer>(c => c.IsActive)
        ];

        (await NamesAsync(Specifications.Exactly(3, criteria))).ShouldBe(["Alice", "Eve"]);
        (await NamesAsync(Specifications.AtLeast(2, criteria))).ShouldBe(["Alice", "Carol", "100% Dave", "Eve"]);
        (await NamesAsync(Specifications.AtMost(1, criteria))).ShouldBe(["Bob"]);
    }

    [Fact]
    public async Task Property_Builders_Should_Translate()
    {
        var specification = Property<Customer>.For(c => c.Age).InRange(18, 40)
            .And(Property<Customer>.For(c => c.Name).StartsWith("A").Or(Property<Customer>.For(c => c.Email).IsNull()));

        (await NamesAsync(specification)).ShouldBe(["Alice"]);
    }

    [Fact]
    public async Task String_Comparisons_And_Value_Type_Null_Checks_Should_Translate()
    {
        PropertySpecification<Customer, string> name = Property<Customer>.For(c => c.Name);

        (await NamesAsync(name.GreaterThan("Bob"))).ShouldBe(["Carol", "Eve"]);
        (await NamesAsync(name.InRange("Alice", "Bob"))).ShouldBe(["Alice", "Bob"]);
        (await NamesAsync(Property<Customer>.For(c => c.Age).IsNull())).ShouldBeEmpty();
        (await NamesAsync(Property<Customer>.For(c => c.Age).IsNotNull())).Count.ShouldBe(5);
    }

    [Fact]
    public async Task WithinLastDays_Should_Translate_And_Exclude_Future_Dates()
    {
        var clock = new FixedClock(new DateTimeOffset(2025, 12, 1, 0, 0, 0, TimeSpan.Zero));

        (await NamesAsync(Temporal<Customer>.For(c => c.JoinedAt, clock).WithinLastDays(365))).ShouldBe(["Bob", "100% Dave"]);
    }

    [Fact]
    public async Task Time_Travel_Should_Translate()
    {
        var clock = new FixedClock(new DateTimeOffset(2025, 12, 1, 0, 0, 0, TimeSpan.Zero));
        ISpecification<Customer> recent = Temporal<Customer>.For(c => c.JoinedAt, clock).WithinLastDays(365);

        (await NamesAsync(recent)).ShouldBe(["Bob", "100% Dave"]);
        (await NamesAsync(recent.AsOf(new DateTimeOffset(2026, 3, 10, 0, 0, 0, TimeSpan.Zero)))).ShouldBe(["100% Dave", "Eve"]);
        (await NamesAsync(recent.Shifted(TimeSpan.FromDays(120)))).ShouldBe(["100% Dave", "Eve"]);
        (await NamesAsync(recent.Leaving(TimeSpan.FromDays(120)))).ShouldBe(["Bob"]);
        (await NamesAsync(recent.Entering(TimeSpan.FromDays(120)))).ShouldBe(["Eve"]);

        // A hand-written lambda reading the system clock travels too.
        ISpecification<Customer> joined = Spec.Where<Customer>(c => c.JoinedAt <= DateTime.UtcNow);
        (await NamesAsync(joined.AsOf(new DateTimeOffset(2025, 1, 1, 0, 0, 0, TimeSpan.Zero)))).ShouldBe(["Alice", "Carol"]);
        _db.Customers.WithSpecification(joined.AsOf(DateTimeOffset.UnixEpoch)).ToQueryString().ShouldContain("@");
    }

    [Fact]
    public async Task A_Filter_Parsed_From_Text_Should_Translate_With_Parameters()
    {
        ISpecification<Customer> specification = Spec.Parse<Customer>("Age >= 18 and (Name startswith 'A' or Tier = 'Gold')");

        string sql = _db.Customers.WithSpecification(specification).ToQueryString();

        (await NamesAsync(specification)).ShouldBe(["Alice", "Carol", "Eve"]);
        sql.ShouldContain("@");
    }

    [Fact]
    public async Task Relative_Time_Should_Translate_And_Follow_The_Clock()
    {
        var clock = new FixedClock(new DateTimeOffset(2026, 3, 10, 0, 0, 0, TimeSpan.Zero));
        ISpecification<Customer> recent = Temporal<Customer>.For(c => c.JoinedAt, clock).WithinLastDays(365);

        (await NamesAsync(recent)).ShouldBe(["100% Dave", "Eve"]);
        (await NamesAsync(Temporal<Customer>.For(c => c.JoinedAt).InYear(2025))).ShouldBe(["Bob", "100% Dave"]);
    }

    [Fact]
    public async Task A_Specification_Mapped_Over_A_Collection_Should_Translate()
    {
        ISpecification<Order> large = Spec.Where<Order>(o => o.Total > 100);

        (await NamesAsync(large.ForAny<Customer, Order>(c => c.Orders))).ShouldBe(["Alice", "100% Dave"]);
        (await NamesAsync(large.ForNone<Customer, Order>(c => c.Orders))).ShouldBe(["Bob", "Carol", "Eve"]);
    }

    [Fact]
    public async Task An_Array_Contains_Written_In_Current_CSharp_Should_Translate_On_Every_Provider_Version()
    {
        // Since C# 14 this binds to MemoryExtensions.Contains over a span, which Entity Framework
        // Core 8 cannot translate. The library rewrites it to Enumerable.Contains before the
        // provider sees it.
        int[] ids = [1, 3, 5];
        ISpecification<Customer> specification = Spec.Where<Customer>(c => ids.Contains(c.Id));

        (await NamesAsync(specification)).ShouldBe(["Alice", "Carol", "Eve"]);

        var query = Spec.Query<Customer>().Where(specification).OrderBy(c => c.Id);
        (await _db.Customers.ToListAsync(query, Ct)).Select(c => c.Name).ShouldBe(["Alice", "Carol", "Eve"]);

        // A specification class hands over its lambda exactly as written.
        var fromClass = new CustomersWithId([2, 4]);
        (await NamesAsync(fromClass)).ShouldBe(["Bob", "100% Dave"]);
        (await NamesAsync(fromClass & new AdultSpecification())).ShouldBe(["100% Dave"]);
        (await _db.Customers.ToListAsync(Spec.Query<Customer>().Where(fromClass).OrderBy(c => c.Id), Ct)).Count.ShouldBe(2);
    }

    [Fact]
    public async Task Simplified_And_Named_Specifications_Should_Translate()
    {
        ISpecification<Customer> adult = new AdultSpecification().Named("Adult").WithMessage("Must be an adult.");
        ISpecification<Customer> redundant = adult.And(adult).And(Spec.Where<Customer>(c => true));

        (await NamesAsync(redundant.Simplify())).ShouldBe(["Alice", "Carol", "100% Dave", "Eve"]);
    }

    [Fact]
    public async Task A_Parameterised_Specification_Should_Translate()
    {
        var olderThan = Spec.Parameterized<Customer, int>((c, age) => c.Age > age);

        (await NamesAsync(olderThan.Bind(40))).ShouldBe(["Carol", "100% Dave"]);
    }

    [Fact]
    public async Task A_Scorecard_Should_Rank_In_The_Database()
    {
        var scorecard = Scorecard.For<Customer>()
            .Add(new GoldSpecification(), 2, "Gold")
            .Add(c => c.IsActive, 1, "Active");

        var ranked = await _db.Customers
            .OrderByDescending(scorecard.ToExpression())
            .ThenBy(c => c.Id)
            .Select(c => c.Name)
            .ToListAsync(Ct);

        ranked.ShouldBe(["Alice", "Eve", "Carol", "Bob", "100% Dave"]);
    }
}
