using System.Linq.Expressions;
using Microsoft.Data.Sqlite;

namespace Masterly.Specification.EntityFrameworkCore.UnitTests;

/// <summary>
/// Follow-up FQ17: a value read through a missing optional navigation in a position that is evaluated only sometimes,
/// such as the right side of ??, is NULL on SQLite (EF Core 8, 10 and 11) when its navigation is not proved present;
/// in memory it must be the same, not throw. Keys whose reads are guarded, or that read no link there, are sent as EF's
/// own OrderBy.
/// </summary>
public sealed class BreakItFollowup2QueryCoalesceTests : IDisposable
{
    private readonly SqliteConnection _connection = new("DataSource=:memory:");
    private readonly DbContextOptions<LibraryContext> _options;

    public BreakItFollowup2QueryCoalesceTests()
    {
        _connection.Open();
        _options = new DbContextOptionsBuilder<LibraryContext>().UseSqlite(_connection).Options;

        using LibraryContext seed = new(_options);
        seed.Database.EnsureCreated();
        Author ann = new() { Id = 1, Name = "Ann", Bonus = 5, Active = true, Rank = 10 };
        Author bob = new() { Id = 2, Name = "Bob", Rank = 3 };
        seed.AddRange(ann, bob);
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
    public void The_Right_Side_Of_Coalesce_Through_A_Missing_Link_Should_Agree_With_Sqlite()
    {
        AssertAgree(b => b.Author!.Bonus ?? b.Author!.Rank, null, 3, 5);
        AssertAgree(b => (b.Price > 3 ? (int?)b.Price : null) ?? b.Author!.Rank, null, 3, 5);
        AssertAgree(b => (b.Author!.Bonus ?? b.Author!.Rank) + b.Price, null, 0);
        AssertAgree(b => b.Author!.Bonus ?? (b.Id > 2 ? b.Author!.Rank : 0), null, 0);
    }

    [Fact]
    public void A_Value_That_Falls_Back_Or_Is_Tested_Through_A_Missing_Link_Should_Agree_With_Sqlite()
    {
        AssertAgree(b => (b.Author!.Bonus ?? (int?)b.Author!.Rank) ?? 7, 3, 7);
        AssertAgree(b => (b.Id > 2 ? b.Author!.Bonus : null) ?? 0, 0);
        AssertAgree(b => (b.Author!.Bonus ?? b.Author!.Rank) > 4 ? 1 : 2, 1);
        AssertAgree(b => (b.Id > 2 ? b.Author!.Rank : 0) > 4 ? 1 : 2, 1);

        // EF Core 8 gives NULL for a comparison of a COALESCE through a missing navigation; EF Core 10 and 11 give false.
        if (Environment.Version.Major >= 10)
            AssertAgree(b => (b.Author!.Bonus ?? b.Author!.Rank) > 4, false);
    }

    [Fact]
    public void A_Guarded_Coalesce_Should_Be_Sent_As_It_Is_And_Agree_With_Sqlite()
    {
        AssertSentAsItIs(b => b.Author!.Bonus ?? 0);
        AssertSentAsItIs(b => b.Author!.Bonus ?? b.Price);
        AssertSentAsItIs(b => b.Author != null ? b.Author.Bonus ?? b.Author.Rank : 0);
        AssertSentAsItIs(b => (b.Author!.Bonus ?? (int?)b.Author!.Rank) ?? 7);
        AssertSentAsItIs(b => (b.Id > 2 ? b.Author!.Bonus : null) ?? 0);
        AssertSentAsItIs(b => (b.Author!.Bonus ?? b.Author!.Rank) > 4 ? 1 : 2);

        AssertAgree(b => b.Author!.Bonus ?? b.Price, 1, 5);
        AssertAgree(b => b.Author != null ? b.Author.Bonus ?? b.Author.Rank : 0, 0, 3);
    }

    private void AssertSentAsItIs<TKey>(Expression<Func<Book, TKey>> key)
    {
        using LibraryContext context = new(_options);

        context.Books.WithSpecification(new QuerySpecification<Book>().OrderBy(key)).ToQueryString()
            .ShouldBe(context.Books.OrderBy(key).ToQueryString(), key.ToString());
    }

    // Orders by the key in both directions, then seeks after each position, against the database and in memory over
    // the same rows loaded with their navigations.
    private void AssertAgree<TKey>(Expression<Func<Book, TKey>> key, params object?[] afters)
    {
        using LibraryContext context = new(_options);
        List<Book> loaded = [.. context.Books.Include(b => b.Author)];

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

        public int? Bonus { get; set; }

        public bool Active { get; set; }

        public int Rank { get; set; }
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
