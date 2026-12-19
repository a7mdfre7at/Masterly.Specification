using Microsoft.Data.Sqlite;
using Xunit;

namespace Masterly.Specification.EntityFrameworkCore.UnitTests;

/// <summary>
/// Break-it pass 4, area filters-p3-fixes: parsed filters against SQLite compared with in-memory evaluation.
/// </summary>
public sealed class BreakItP4FiltersP3FixesEfProbeTests(ITestOutputHelper output) : IDisposable
{
    private readonly TestDatabase _database = new();

    public void Dispose()
    {
        _database.Dispose();
    }

    public class ProbeRow
    {
        public int Id { get; set; }
        public string Name { get; set; } = "";
        public int? Score { get; set; }
        public double? Ratio { get; set; }
        public DateTime? Seen { get; set; }
    }

    public class ProbeContext(DbContextOptions<ProbeContext> options) : DbContext(options)
    {
        public DbSet<ProbeRow> Rows => Set<ProbeRow>();
    }

    private (List<string> InMemory, List<string> InSql) RunOnCustomers(ISpecification<Customer> specification)
    {
        using ShopContext context = _database.CreateContext();
        List<Customer> all = context.Customers.AsNoTracking().ToList();

        List<string> inMemory = all.Where(specification.IsSatisfiedBy).Select(c => c.Name).Order().ToList();
        IQueryable<string> query = context.Customers.Where(specification).Select(c => c.Name);
        output.WriteLine(query.ToQueryString());
        List<string> inSql = query.ToList().Order().ToList();

        return (inMemory, inSql);
    }

    private (List<string> InMemory, List<string> InSql) RunOnRows(ISpecification<ProbeRow> specification)
    {
        using SqliteConnection connection = new("DataSource=:memory:");
        connection.Open();
        using ProbeContext context = new(new DbContextOptionsBuilder<ProbeContext>().UseSqlite(connection).Options);
        context.Database.EnsureCreated();
        context.AddRange(
            new ProbeRow { Name = "low", Score = 3, Ratio = 0.5, Seen = new DateTime(2024, 1, 1) },
            new ProbeRow { Name = "high", Score = 9, Ratio = 9.5, Seen = new DateTime(2026, 1, 1) },
            new ProbeRow { Name = "none", Score = null, Ratio = null, Seen = null });
        context.SaveChanges();

        List<ProbeRow> all = context.Rows.AsNoTracking().ToList();
        List<string> inMemory = all.Where(specification.IsSatisfiedBy).Select(c => c.Name).Order().ToList();
        IQueryable<string> query = context.Rows.Where(specification).Select(c => c.Name);
        output.WriteLine(query.ToQueryString());
        List<string> inSql = query.ToList().Order().ToList();

        return (inMemory, inSql);
    }

    [Theory]
    [InlineData("Email > null")]
    [InlineData("Email >= null")]
    [InlineData("Email between null and 'm'")]
    [InlineData("not (Email > null)")]
    [InlineData("Email <= null")]
    public void A_Parsed_String_Ordering_Against_Null_Should_Agree_In_Sql_And_In_Memory(string text)
    {
        (List<string> inMemory, List<string> inSql) = RunOnCustomers(Spec.Parse<Customer>(text));
        output.WriteLine($"memory: [{string.Join(", ", inMemory)}] sql: [{string.Join(", ", inSql)}]");

        inSql.ShouldBe(inMemory);
    }

    [Theory]
    [InlineData("""{"field":"Email","operator":"gt"}""")]
    [InlineData("""{"field":"Email","operator":"between","value":[null,"m"]}""")]
    public void A_Json_String_Ordering_Without_A_Value_Should_Agree_In_Sql_And_In_Memory(string json)
    {
        (List<string> inMemory, List<string> inSql) = RunOnCustomers(Spec.FromJson<Customer>(json));
        output.WriteLine($"memory: [{string.Join(", ", inMemory)}] sql: [{string.Join(", ", inSql)}]");

        inSql.ShouldBe(inMemory);
    }

    [Theory]
    [InlineData("not (Email < 'm')")]
    [InlineData("Email not between 'a' and 'c'")]
    [InlineData("Email >= 'b' and Email <= 'e'")]
    [InlineData("Email not in ('bob@example.com')")]
    [InlineData("Email in ('bob@example.com', null)")]
    [InlineData("Email not in ('bob@example.com', null)")]
    [InlineData("Email not contains 'example'")]
    [InlineData("Email != 'bob@example.com'")]
    public void Parsed_String_Filters_Should_Agree_In_Sql_And_In_Memory(string text)
    {
        (List<string> inMemory, List<string> inSql) = RunOnCustomers(Spec.Parse<Customer>(text));
        output.WriteLine($"memory: [{string.Join(", ", inMemory)}] sql: [{string.Join(", ", inSql)}]");

        inSql.ShouldBe(inMemory);
    }

    [Theory]
    [InlineData("not (Score > 5)")]
    [InlineData("Score not between 1 and 5")]
    [InlineData("not (Score <= 5)")]
    [InlineData("not (Ratio >= 1)")]
    [InlineData("not (Seen > '2025-01-01')")]
    [InlineData("Score != 3")]
    [InlineData("Score not in (3)")]
    [InlineData("Score > 5")]
    [InlineData("not (Score > null)")]
    public void Parsed_Filters_On_A_Nullable_Value_Should_Agree_In_Sql_And_In_Memory(string text)
    {
        (List<string> inMemory, List<string> inSql) = RunOnRows(Spec.Parse<ProbeRow>(text));
        output.WriteLine($"memory: [{string.Join(", ", inMemory)}] sql: [{string.Join(", ", inSql)}]");

        inSql.ShouldBe(inMemory);
    }
}
