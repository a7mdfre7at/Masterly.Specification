using Microsoft.Data.Sqlite;

namespace Masterly.Specification.EntityFrameworkCore.UnitTests;

/// <summary>
/// Break-it pass 3: keyset paging over a key that is declared non-nullable yet is null in the database,
/// and GetByIdAsync probes. A failing test is a defect.
/// </summary>
public sealed class BreakItP3KeysetAttackTests : IDisposable
{
    private readonly SqliteConnection _connection = new("DataSource=:memory:");
    private readonly DbContextOptions<LibraryContext> _options;

    public BreakItP3KeysetAttackTests()
    {
        _connection.Open();
        _options = new DbContextOptionsBuilder<LibraryContext>().UseSqlite(_connection).Options;

        using LibraryContext seed = new(_options);
        seed.Database.EnsureCreated();
        Author ann = new() { Id = 1, Name = "Ann" };
        Author bob = new() { Id = 2, Name = "Bob" };
        seed.AddRange(ann, bob);
        seed.AddRange(
            new Book { Id = 1, Title = "No author" },
            new Book { Id = 2, Title = "By Bob", Author = bob },
            new Book { Id = 3, Title = "By Ann", Author = ann });
        seed.Add(new GuidKeyed { Id = Guid.Parse("11111111-1111-1111-1111-111111111111"), Name = "g" });
        seed.Add(new StringKeyed { Id = "abc", Name = "s" });
        seed.SaveChanges();
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose() => _connection.Dispose();

    private sealed class Repository<T>(DbContext context) : RepositoryBase<T>(context)
        where T : class;

    // The key is unique: every book has a different author name, one has none. Author.Name is declared
    // non-nullable, so KeyCanBeNull is false, but the optional navigation makes the key NULL in SQL.

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Paging_By_PageRequest_Should_Reach_Every_Row_When_The_Key_Goes_Through_An_Optional_Navigation(bool descending)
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

            // The key can hold null, so the first page is a plain Take (README, KeysetPage contract).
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

        seen.Order().ShouldBe([1, 2, 3]);
    }

    // The same key given as sort text, as an HTTP API would pass it on.

    [Theory]
    [InlineData("Author.Name")]
    [InlineData("Author.Name desc")]
    public async Task Paging_By_PageRequest_Should_Reach_Every_Row_When_The_Sort_Text_Goes_Through_An_Optional_Navigation(string ordering)
    {
        await using LibraryContext context = new(_options);

        List<int> seen = [];
        object? after = null;

        for (int page = 0; page < 10; page++)
        {
            QuerySpecification<Book, KeyValuePair<int, string?>> spec = new QuerySpecification<Book>().OrderBy(ordering)
                .Select(b => new KeyValuePair<int, string?>(b.Id, b.Author!.Name));

            // The key can hold null, so the first page is a plain Take (README, KeysetPage contract).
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

        seen.Order().ShouldBe([1, 2, 3]);
    }

    [Fact]
    public void Ordering_By_A_Key_Through_An_Optional_Navigation_Should_Order_Nulls_Explicitly()
    {
        using LibraryContext context = new(_options);

        string sql = context.Books.WithSpecification(new QuerySpecification<Book>().OrderBy(b => b.Author!.Name)).ToQueryString();

        // The key is NULL for a book without an author; PostgreSQL would sort it last.
        sql.ShouldContain("IS NOT NULL");
    }

    [Fact]
    public async Task GetByIdAsync_Probes()
    {
        await using LibraryContext context = new(_options);

        (await new Repository<Book>(context).GetByIdAsync(2L, Ct)).ShouldNotBeNull().Title.ShouldBe("By Bob");
        (await new Repository<Book>(context).GetByIdAsync<int?>(2, Ct)).ShouldNotBeNull().Title.ShouldBe("By Bob");
        (await new Repository<Book>(context).GetByIdAsync<object>(2, Ct)).ShouldNotBeNull().Title.ShouldBe("By Bob");
        (await new Repository<Book>(context).GetByIdAsync((short)2, Ct)).ShouldNotBeNull().Title.ShouldBe("By Bob");
        (await new Repository<GuidKeyed>(context).GetByIdAsync(Guid.Parse("11111111-1111-1111-1111-111111111111"), Ct)).ShouldNotBeNull();
        (await new Repository<GuidKeyed>(context).GetByIdAsync<object>(Guid.Parse("11111111-1111-1111-1111-111111111111"), Ct)).ShouldNotBeNull();
        (await new Repository<StringKeyed>(context).GetByIdAsync("abc", Ct)).ShouldNotBeNull();
        (await new Repository<StringKeyed>(context).GetByIdAsync("ABC", Ct)).ShouldBeNull();
        (await new Repository<StringKeyed>(context).GetByIdAsync<object>("abc", Ct)).ShouldNotBeNull();
    }

    public sealed class Author
    {
        public int Id { get; set; }

        public string Name { get; set; } = "";
    }

    public sealed class Book
    {
        public int Id { get; set; }

        public string Title { get; set; } = "";

        public int? AuthorId { get; set; }

        public Author? Author { get; set; }
    }

    public sealed class GuidKeyed
    {
        public Guid Id { get; set; }

        public string Name { get; set; } = "";
    }

    public sealed class StringKeyed
    {
        public string Id { get; set; } = "";

        public string Name { get; set; } = "";
    }

    public sealed class LibraryContext(DbContextOptions<LibraryContext> options) : DbContext(options)
    {
        public DbSet<Book> Books => Set<Book>();

        public DbSet<Author> Authors => Set<Author>();

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            modelBuilder.Entity<Author>().Property(a => a.Id).ValueGeneratedNever();
            modelBuilder.Entity<Book>().Property(b => b.Id).ValueGeneratedNever();
            modelBuilder.Entity<GuidKeyed>();
            modelBuilder.Entity<StringKeyed>();
        }
    }
}
