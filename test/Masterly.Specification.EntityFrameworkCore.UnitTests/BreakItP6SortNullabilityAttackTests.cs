using Microsoft.Data.Sqlite;

namespace Masterly.Specification.EntityFrameworkCore.UnitTests;

/// <summary>
/// Break-it pass 6: keyset paging over a sort key that goes through an optional navigation and ends in a
/// value type. A failing test is a defect; tests named Control_ pin the behaviour the attack is compared with.
/// </summary>
public sealed class BreakItP6SortNullabilityAttackTests : IDisposable
{
    private readonly SqliteConnection _connection = new("DataSource=:memory:");
    private readonly DbContextOptions<LibraryContext> _options;

    public BreakItP6SortNullabilityAttackTests()
    {
        _connection.Open();
        _options = new DbContextOptionsBuilder<LibraryContext>().UseSqlite(_connection).Options;

        using LibraryContext seed = new(_options);
        seed.Database.EnsureCreated();
        Author ann = new() { Id = 1, Name = "Ann", Rank = 10 };
        Author bob = new() { Id = 2, Name = "Bob", Rank = 20 };
        seed.AddRange(ann, bob);
        seed.AddRange(
            new Book { Id = 1, Title = "No author" },
            new Book { Id = 2, Title = "By Bob", Author = bob },
            new Book { Id = 3, Title = "By Ann", Author = ann },
            new Book { Id = 4, Title = "No author either" });
        seed.SaveChanges();
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose() => _connection.Dispose();

    // Author is optional, so b.Author!.Rank is NULL in SQL for a book without an author. The key type is int.

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Paging_By_PageRequest_Should_Reach_Every_Row_When_A_Value_Key_Goes_Through_An_Optional_Navigation(bool descending)
    {
        await using LibraryContext context = new(_options);

        List<int> seen = [];
        object? after = null;

        for (int page = 0; page < 10; page++)
        {
            QuerySpecification<Book, KeyValuePair<int, int?>> spec = (descending
                    ? new QuerySpecification<Book>().OrderByDescending(b => b.Author!.Rank)
                    : new QuerySpecification<Book>().OrderBy(b => b.Author!.Rank))
                .Select(b => new KeyValuePair<int, int?>(b.Id, (int?)b.Author!.Rank));

            // As for the string key of BI-3.8: the first page is a plain Take, KeysetPage for the pages after it.
            if (page == 0)
                spec.Take(1);
            else
                spec.Page(new KeysetPage(after, 1));

            List<KeyValuePair<int, int?>> rows = await context.Books.ToListAsync(spec, Ct);
            if (rows.Count == 0)
                break;

            seen.AddRange(rows.Select(r => r.Key));
            after = rows[^1].Value;
        }

        // Books 1 and 4 share the null key, so one of them is skipped by any keyset; every other row must come once.
        seen.Distinct().Count().ShouldBe(seen.Count, $"rows repeated: {string.Join(",", seen)}");
        seen.ShouldContain(2);
        seen.ShouldContain(3);
        seen.Any(id => id is 1 or 4).ShouldBeTrue($"no book without an author was returned: {string.Join(",", seen)}");
    }

    [Theory]
    [InlineData("Author.Rank")]
    [InlineData("Author.Rank desc")]
    public async Task Paging_By_PageRequest_Should_Reach_Every_Row_When_Sort_Text_Names_A_Value_Key_Through_An_Optional_Navigation(string ordering)
    {
        await using LibraryContext context = new(_options);

        List<int> seen = [];
        object? after = null;

        for (int page = 0; page < 10; page++)
        {
            QuerySpecification<Book, KeyValuePair<int, int?>> spec = new QuerySpecification<Book>().OrderBy(ordering)
                .Select(b => new KeyValuePair<int, int?>(b.Id, (int?)b.Author!.Rank));

            if (page == 0)
                spec.Take(1);
            else
                spec.Page(new KeysetPage(after, 1));

            List<KeyValuePair<int, int?>> rows = await context.Books.ToListAsync(spec, Ct);
            if (rows.Count == 0)
                break;

            seen.AddRange(rows.Select(r => r.Key));
            after = rows[^1].Value;
        }

        seen.Distinct().Count().ShouldBe(seen.Count, $"rows repeated: {string.Join(",", seen)}");
        seen.ShouldContain(2);
        seen.ShouldContain(3);
        seen.Any(id => id is 1 or 4).ShouldBeTrue($"no book without an author was returned: {string.Join(",", seen)}");
    }

    [Fact]
    public void Ordering_By_A_Value_Key_Through_An_Optional_Navigation_Should_Order_Nulls_Explicitly()
    {
        using LibraryContext context = new(_options);

        string sql = context.Books.WithSpecification(new QuerySpecification<Book>().OrderBy(b => b.Author!.Rank)).ToQueryString();

        // The key is NULL for a book without an author; PostgreSQL would sort it last.
        sql.ShouldContain("IS NOT NULL");
    }

    // Control: the string key through the same navigation, which pass 5 fixed.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Control_Paging_By_PageRequest_Reaches_Every_Row_When_A_String_Key_Goes_Through_An_Optional_Navigation(bool descending)
    {
        await using LibraryContext context = new(_options);

        List<int> seen = [];
        object? after = null;

        for (int page = 0; page < 10; page++)
        {
            QuerySpecification<Book, KeyValuePair<int, string?>> spec = (descending
                    ? new QuerySpecification<Book>().OrderByDescending(b => b.Author!.Name)
                    : new QuerySpecification<Book>().OrderBy(b => b.Author!.Name))
                .Select(b => new KeyValuePair<int, string?>(b.Id, b.Author!.Name));

            if (page == 0)
                spec.Take(1);
            else
                spec.Page(new KeysetPage(after, 1));

            List<KeyValuePair<int, string?>> rows = await context.Books.ToListAsync(spec, Ct);
            if (rows.Count == 0)
                break;

            seen.AddRange(rows.Select(r => r.Key));
            after = rows[^1].Value;
        }

        seen.Distinct().Count().ShouldBe(seen.Count, $"rows repeated: {string.Join(",", seen)}");
        seen.ShouldContain(2);
        seen.ShouldContain(3);
        seen.Any(id => id is 1 or 4).ShouldBeTrue();
    }

    public sealed class Author
    {
        public int Id { get; set; }

        public string Name { get; set; } = "";

        public int Rank { get; set; }
    }

    public sealed class Book
    {
        public int Id { get; set; }

        public string Title { get; set; } = "";

        public int? AuthorId { get; set; }

        public Author? Author { get; set; }
    }

    public sealed class LibraryContext(DbContextOptions<LibraryContext> options) : DbContext(options)
    {
        public DbSet<Book> Books => Set<Book>();

        public DbSet<Author> Authors => Set<Author>();

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            modelBuilder.Entity<Author>().Property(a => a.Id).ValueGeneratedNever();
            modelBuilder.Entity<Book>().Property(b => b.Id).ValueGeneratedNever();
        }
    }
}
