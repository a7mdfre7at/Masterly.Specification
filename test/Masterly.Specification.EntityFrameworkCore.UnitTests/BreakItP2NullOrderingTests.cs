using Microsoft.Data.Sqlite;

namespace Masterly.Specification.EntityFrameworkCore.UnitTests;

/// <summary>
/// Break-it pass 2, BI-2.16: keyset paging assumes null sorts first ascending and last descending,
/// which only SQLite and SQL Server do by default. The ordering of a nullable key must say so
/// explicitly, so that PostgreSQL (nulls last ascending) pages the same way.
/// </summary>
public sealed class BreakItP2NullOrderingTests : IDisposable
{
    private readonly SqliteConnection _connection = new("DataSource=:memory:");
    private readonly DbContextOptions<RowContext> _options;

    public BreakItP2NullOrderingTests()
    {
        _connection.Open();
        _options = new DbContextOptionsBuilder<RowContext>().UseSqlite(_connection).Options;

        using RowContext seed = new(_options);
        seed.Database.EnsureCreated();
        seed.AddRange(
            new Row { Id = 1, Key = 9 },
            new Row { Id = 2, Key = null },
            new Row { Id = 3, Key = 7 },
            new Row { Id = 4, Key = 8 });
        seed.SaveChanges();
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose() => _connection.Dispose();

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Ordering_A_Nullable_Key_Should_Order_By_A_Null_Test_First(bool descending)
    {
        using RowContext db = new(_options);
        QuerySpecification<Row> query = descending
            ? Spec.Query<Row>().OrderByDescending(r => r.Key)
            : Spec.Query<Row>().OrderBy(r => r.Key);

        string sql = db.Rows.WithSpecification(query).ToQueryString();
        string orderBy = sql[sql.IndexOf("ORDER BY", StringComparison.Ordinal)..];

        orderBy.ShouldContain("NULL");
        orderBy.IndexOf("NULL", StringComparison.Ordinal)
            .ShouldBeLessThan(orderBy.LastIndexOf("\"Key\"", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Keyset_Paging_A_Nullable_Key_Should_Return_Every_Row_Once(bool descending)
    {
        await using RowContext db = new(_options);
        QuerySpecification<Row> Ordered() => descending
            ? Spec.Query<Row>().OrderByDescending(r => r.Key)
            : Spec.Query<Row>().OrderBy(r => r.Key);

        List<int> seen = [];
        QuerySpecification<Row> query = Ordered().Take(2);

        for (int guard = 0; guard < 10; guard++)
        {
            List<Row> page = await db.Rows.AsNoTracking().ToListAsync(query, Ct);
            if (page.Count == 0)
                break;

            seen.AddRange(page.Select(r => r.Id));
            query = Ordered().Page(new KeysetPage(page[^1].Key, 2));
        }

        seen.Order().ShouldBe([1, 2, 3, 4]);
    }

    public sealed class Row
    {
        public int Id { get; set; }

        public int? Key { get; set; }
    }

    public sealed class RowContext(DbContextOptions<RowContext> options) : DbContext(options)
    {
        public DbSet<Row> Rows => Set<Row>();

        protected override void OnModelCreating(ModelBuilder modelBuilder) =>
            modelBuilder.Entity<Row>().Property(r => r.Id).ValueGeneratedNever();
    }
}
