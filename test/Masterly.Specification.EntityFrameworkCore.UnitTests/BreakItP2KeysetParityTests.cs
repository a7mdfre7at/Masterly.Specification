using System.Linq.Expressions;
using Microsoft.Data.Sqlite;

namespace Masterly.Specification.EntityFrameworkCore.UnitTests;

/// <summary>
/// Break-it pass 2: keyset paging over nullable keys of several types, SQL against in memory,
/// walking every page. A failing test is a defect.
/// </summary>
public sealed class BreakItP2KeysetParityTests : IDisposable
{
    private readonly SqliteConnection _connection = new("DataSource=:memory:");
    private readonly DbContextOptions<BoardContext> _options;

    public BreakItP2KeysetParityTests()
    {
        _connection.Open();
        _options = new DbContextOptionsBuilder<BoardContext>().UseSqlite(_connection).Options;

        using BoardContext seed = new(_options);
        seed.Database.EnsureCreated();
        seed.AddRange(Rows());
        seed.SaveChanges();
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose() => _connection.Dispose();

    private static Card[] Rows() =>
    [
        new() { Id = 1, Rank = 30, Score = 1.5, At = new DateTime(2024, 1, 1), Level = Tier.Gold, Code = "b", Token = Guid.Parse("00000000-0000-0000-0000-000000000003"), Big = 5 },
        new() { Id = 2, Rank = null, Score = null, At = null, Level = null, Code = null, Token = null, Big = null },
        new() { Id = 3, Rank = 10, Score = -2, At = new DateTime(2023, 1, 1), Level = Tier.Standard, Code = "a", Token = Guid.Parse("00000000-0000-0000-0000-000000000001"), Big = long.MaxValue },
        new() { Id = 4, Rank = 20, Score = 0, At = new DateTime(2025, 1, 1), Level = null, Code = "c", Token = Guid.Parse("00000000-0000-0000-0000-000000000002"), Big = long.MinValue },
        new() { Id = 5, Rank = 0, Score = 99, At = new DateTime(2022, 1, 1), Level = null, Code = "", Token = Guid.Parse("00000000-0000-0000-0000-000000000004"), Big = 0 }
    ];

    public static TheoryData<string, bool, int> Cases()
    {
        TheoryData<string, bool, int> data = [];
        foreach (string key in new[] { "Rank", "Score", "At", "Code", "Token", "Big" })
        foreach (bool descending in new[] { false, true })
        foreach (int size in new[] { 1, 2, 3 })
            data.Add(key, descending, size);

        return data;
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public async Task Keyset_Paging_Should_Return_Every_Row_Once_And_Agree_With_In_Memory(string key, bool descending, int size)
    {
        await using BoardContext db = new(_options);
        List<Card> all = await db.Cards.AsNoTracking().ToListAsync(Ct);

        Func<Card, object?> read = key switch
        {
            "Rank" => c => c.Rank,
            "Score" => c => c.Score,
            "At" => c => c.At,
            "Code" => c => c.Code,
            "Token" => c => c.Token,
            _ => c => c.Big
        };

        QuerySpecification<Card> Ordered() => key switch
        {
            "Rank" => Order(c => c.Rank),
            "Score" => Order(c => c.Score),
            "At" => Order(c => c.At),
            "Code" => Order(c => c.Code),
            "Token" => Order(c => c.Token),
            _ => Order(c => c.Big)
        };

        QuerySpecification<Card> Order<TKey>(Expression<Func<Card, TKey>> selector) =>
            descending ? Spec.Query<Card>().OrderByDescending(selector) : Spec.Query<Card>().OrderBy(selector);

        List<int> fromSql = [];
        List<int> fromMemory = [];

        // First page with a plain Take, as the README says for a nullable key; then page requests.
        QuerySpecification<Card> query = Ordered().Take(size);

        for (int guard = 0; guard < 10; guard++)
        {
            PagedResult<Card> sql = await db.Cards.AsNoTracking().ToPagedResultAsync(query, Ct);
            PagedResult<Card> memory = query.ToPagedResult(all);

            sql.Items.Select(c => c.Id).ShouldBe(memory.Items.Select(c => c.Id), $"page {guard + 1}");
            sql.HasNextPage.ShouldBe(memory.HasNextPage, $"page {guard + 1}");

            fromSql.AddRange(sql.Items.Select(c => c.Id));
            fromMemory.AddRange(memory.Items.Select(c => c.Id));

            if (sql.Items.Count == 0)
                break;

            query = Ordered().Page(new KeysetPage(read(sql.Items[^1]), size));
        }

        fromSql.Order().ShouldBe([1, 2, 3, 4, 5]);
        fromMemory.Order().ShouldBe([1, 2, 3, 4, 5]);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Keyset_Paging_Over_A_Nullable_Enum_Should_Agree_With_In_Memory(bool descending)
    {
        await using BoardContext db = new(_options);
        List<Card> all = await db.Cards.AsNoTracking().ToListAsync(Ct);

        QuerySpecification<Card> ordered = descending
            ? Spec.Query<Card>().OrderByDescending(c => c.Level)
            : Spec.Query<Card>().OrderBy(c => c.Level);

        foreach (object? after in new object?[] { null, Tier.Standard, Tier.Gold })
        {
            QuerySpecification<Card> query = ordered.Clone().Page(new KeysetPage(after, 10));

            List<int> sql = (await db.Cards.AsNoTracking().ToListAsync(query, Ct)).Select(c => c.Id).Order().ToList();
            List<int> memory = query.Evaluate(all).Select(c => c.Id).Order().ToList();

            sql.ShouldBe(memory, $"after {after ?? "null"}");
        }
    }

    public sealed class Card
    {
        public int Id { get; set; }

        public int? Rank { get; set; }

        public double? Score { get; set; }

        public DateTime? At { get; set; }

        public Tier? Level { get; set; }

        public string? Code { get; set; }

        public Guid? Token { get; set; }

        public long? Big { get; set; }
    }

    public sealed class BoardContext(DbContextOptions<BoardContext> options) : DbContext(options)
    {
        public DbSet<Card> Cards => Set<Card>();

        protected override void OnModelCreating(ModelBuilder modelBuilder) =>
            modelBuilder.Entity<Card>().Property(c => c.Id).ValueGeneratedNever();
    }
}
