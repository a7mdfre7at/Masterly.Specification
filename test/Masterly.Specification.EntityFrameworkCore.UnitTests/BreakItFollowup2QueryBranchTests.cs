using System.Linq.Expressions;
using Microsoft.Data.Sqlite;

namespace Masterly.Specification.EntityFrameworkCore.UnitTests;

/// <summary>
/// Follow-ups FQ15 and FQ16: a conditional branch that reads through a missing optional navigation without its test
/// guarding the navigation is NULL on SQLite (EF Core 8, 10 and 11), while a guarded one is not and stays a key that
/// is not nullable (FQ15); EF Core 10 and 11 send a test (a &gt; b) == false as NOT (a &gt; b), unknown when a value is
/// null (FQ16).
/// </summary>
public sealed class BreakItFollowup2QueryBranchTests : IDisposable
{
    private readonly SqliteConnection _connection = new("DataSource=:memory:");
    private readonly DbContextOptions<LibraryContext> _options;

    public BreakItFollowup2QueryBranchTests()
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

    // FQ15
    [Fact]
    public void An_Unguarded_Branch_Through_A_Missing_Link_Should_Agree_With_Sqlite()
    {
        AssertAgree(b => b.Author!.Rank <= 0 ? -1 : b.Author!.Rank, null, -1, 3);
        AssertAgree(b => b.Id > 2 ? b.Author!.Rank : 0, null, 0, 3);
        AssertAgree(b => b.Id > 2 ? b.Author!.Name : "z", null, "Ann");
        AssertAgree(b => b.Id > 1 ? (b.Author != null ? b.Author.Rank : 0) + b.Author!.Rank : -1, null, -1);
        AssertAgree(b => b.Author != null ? (b.Id > 2 ? b.Author.Rank : 0) : (b.Id > 4 ? b.Author!.Rank : -1), null, -1);
    }

    // Keys whose branches read no link, or only links their test guards, are sent to the provider as EF's own OrderBy.
    [Fact]
    public void A_Guarded_Branch_Should_Be_Sent_As_It_Is_And_Agree_With_Sqlite()
    {
        AssertSentAsItIs(b => b.Author != null ? b.Author.Rank : 0);
        AssertSentAsItIs(b => b.Author == null ? 0 : b.Author.Rank);
        AssertSentAsItIs(b => b.Author!.Rank > 0 ? b.Author.Rank : -1);
        AssertSentAsItIs(b => b.Author!.Bonus == null ? 0 : b.Author.Bonus.Value);
        AssertSentAsItIs(b => b.Author!.Active ? b.Author.Rank : 0);
        AssertSentAsItIs(b => b.Author != null && b.Author.Rank > 5 ? b.Author.Rank : 0);
        AssertSentAsItIs(b => b.Author == null || b.Author.Rank < 5 ? 0 : b.Author.Rank);
        AssertSentAsItIs(b => b.Author!.Name.StartsWith("A") ? b.Author.Rank : 0);
        AssertSentAsItIs(b => b.Author != null ? (b.Id > 2 ? b.Author.Rank : 0) : -1);
        AssertSentAsItIs(b => b.Id > 2 ? 1 : 2);

        AssertAgree(b => b.Author != null ? b.Author.Rank : 0, 0, 3);
        AssertAgree(b => b.Author!.Bonus == null ? 0 : b.Author.Bonus.Value, 0);
        AssertAgree(b => b.Author == null || b.Author.Rank < 5 ? 0 : b.Author.Rank, 0);
    }

    // FQ16
    [Fact]
    public void A_Comparison_Test_Equal_To_False_Through_A_Missing_Link_Should_Agree_With_Sqlite()
    {
        AssertAgree(b => (b.Author!.Rank > 5) == false ? 1 : 2, 1);
        AssertAgree(b => (b.Author!.Bonus < 3) == false ? 1 : 2, 1);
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
