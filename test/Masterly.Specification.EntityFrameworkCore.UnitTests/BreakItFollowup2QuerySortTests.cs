using System.Linq.Expressions;
using Microsoft.Data.Sqlite;

namespace Masterly.Specification.EntityFrameworkCore.UnitTests;

/// <summary>
/// Break-it follow-ups FQ6 and FQ7: a sort key that calls a method on a value read through a link that can be null
/// (FQ6), and one that aggregates a collection read through an optional navigation (FQ7), must order and page the
/// same rows in memory as on SQLite. On SQLite, for a book without an author, COUNT and SUM give 0, EXISTS gives
/// false (true for All), MAX, MIN and AVG give NULL, and a string function of a NULL column gives NULL.
/// </summary>
public sealed class BreakItFollowup2QuerySortTests : IDisposable
{
    private readonly SqliteConnection _connection = new("DataSource=:memory:");
    private readonly DbContextOptions<LibraryContext> _options;

    public BreakItFollowup2QuerySortTests()
    {
        _connection.Open();
        _options = new DbContextOptionsBuilder<LibraryContext>().UseSqlite(_connection).Options;

        using LibraryContext seed = new(_options);
        seed.Database.EnsureCreated();
        Author ann = new() { Id = 1, Name = "Ann", Nickname = " an " };
        Author bob = new() { Id = 2, Name = "Bob" };
        Author cy = new() { Id = 3, Name = "Cy", Nickname = "c" };
        seed.AddRange(ann, bob, cy);
        seed.AddRange(
            new Book { Id = 1, Price = 4 },
            new Book { Id = 2, Price = 7, Author = bob },
            new Book { Id = 3, Price = -5, Author = ann },
            new Book { Id = 4, Price = 3, Author = ann },
            new Book { Id = 5, Price = 1 });
        seed.SaveChanges();
    }

    public void Dispose() => _connection.Dispose();

    [Fact]
    public void A_Key_That_Calls_A_Method_On_A_Value_Read_Through_A_Missing_Link_Should_Agree_With_Sqlite()
    {
        AssertAgree(b => b.Author!.Nickname!.Trim().Length, null, 1);
        AssertAgree(b => b.Author!.Nickname!.Trim(), null, "an");
    }

    [Fact]
    public void A_Count_Through_An_Optional_Navigation_Should_Agree_With_Sqlite()
    {
        AssertAgree(b => b.Author!.Books.Count, null, 0, 1);
        AssertAgree(b => b.Author!.Books.Count(), null, 0, 1);
        AssertAgree(b => b.Author!.Books.Count(x => x.Price > 0), null, 0, 1);
        AssertAgree(b => b.Author!.Books.LongCount(), null, 0L, 1L);
    }

    [Fact]
    public void A_Sum_Through_An_Optional_Navigation_Should_Agree_With_Sqlite() =>
        AssertAgree(b => b.Author!.Books.Sum(x => x.Price), null, -2, 0);

    [Fact]
    public void Any_And_All_Through_An_Optional_Navigation_Should_Agree_With_Sqlite()
    {
        AssertAgree(b => b.Author!.Books.Any());
        AssertAgree(b => b.Author!.Books.Any(x => x.Price > 5));
        AssertAgree(b => b.Author!.Books.All(x => x.Price > 0));
    }

    // MAX, MIN and AVG of no rows are NULL in SQL, which is what the in-memory key already gives without an author.
    [Fact]
    public void Max_Min_And_Average_Through_An_Optional_Navigation_Should_Agree_With_Sqlite()
    {
        AssertAgree(b => b.Author!.Books.Max(x => x.Price), null, 3);
        AssertAgree(b => b.Author!.Books.Min(x => x.Price), null, -5);
        AssertAgree(b => b.Author!.Books.Average(x => x.Price), null, -1.0);
    }

    // Orders by the key in both directions, then seeks after each position, against the database and in memory over
    // the same rows loaded with their navigations.
    private void AssertAgree<TKey>(Expression<Func<Book, TKey>> key, params object?[] afters)
    {
        using LibraryContext context = new(_options);
        List<Book> loaded = [.. context.Books.Include(b => b.Author).ThenInclude(a => a!.Books)];

        foreach (bool descending in new[] { false, true })
        {
            QuerySpecification<Book> Ordered() =>
                descending ? new QuerySpecification<Book>().OrderByDescending(key) : new QuerySpecification<Book>().OrderBy(key);

            QuerySpecification<Book> sorted = Ordered().ThenBy(b => b.Id);
            sorted.Evaluate(loaded).Select(b => b.Id).ShouldBe(
                context.Books.WithSpecification(sorted).Select(b => b.Id).ToList(), $"{key} descending: {descending}");

            foreach (object? after in afters)
            {
                QuerySpecification<Book> page = Ordered().Page(new KeysetPage(after, 100));
                page.Evaluate(loaded).Select(b => b.Id).Order().ShouldBe(
                    context.Books.WithSpecification(page).Select(b => b.Id).ToList().Order(), $"{key} descending: {descending}, after {after ?? "null"}");
            }
        }
    }

    public sealed class Author
    {
        public int Id { get; set; }

        public string Name { get; set; } = "";

        public string? Nickname { get; set; }

        public List<Book> Books { get; set; } = [];
    }

    public sealed class Book
    {
        public int Id { get; set; }

        public int Price { get; set; }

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
