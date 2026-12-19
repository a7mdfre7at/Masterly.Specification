using System.Linq.Expressions;
using Microsoft.Data.Sqlite;

namespace Masterly.Specification.EntityFrameworkCore.UnitTests;

/// <summary>
/// Follow-ups FQ13 and FQ14: bool predicate keys and conditionals that read through an optional navigation must order
/// and page the same rows in memory as on SQLite. EF Core gives a comparison or a bool method the value C# gives it
/// with every value read through the missing navigation null (<c>Name.StartsWith("B")</c>, <c>Bonus &gt; 1</c> and
/// <c>Rank == 10</c> are false, <c>Bonus == null</c>, <c>Rank != 10</c> and <c>string.IsNullOrEmpty(Name)</c> are true),
/// while a bool column read through it is NULL, and NOT, AND and OR follow SQL's three-valued logic. A conditional
/// whose test is not true takes its else branch. EF Core 8 gives NULL instead for NOT or AND over a comparison through
/// the navigation, so those cases are checked on EF Core 10 and 11 only.
/// </summary>
public sealed class BreakItFollowup2QueryPredicateTests : IDisposable
{
    private readonly SqliteConnection _connection = new("DataSource=:memory:");
    private readonly DbContextOptions<LibraryContext> _options;

    public BreakItFollowup2QueryPredicateTests()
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

    // FQ13
    [Fact]
    public void A_Bool_Predicate_Through_A_Missing_Link_Should_Agree_With_Sqlite()
    {
        AssertAgree(b => b.Author!.Name.StartsWith("B"), null, false);
        AssertAgree(b => b.Author!.Bonus > 1, null, false);
        AssertAgree(b => b.Author!.Bonus == null, null, false);
        AssertAgree(b => b.Author!.Rank != 10, null, false);
        AssertAgree(b => b.Author!.Name == "Bob", null, false);
        AssertAgree(b => string.IsNullOrEmpty(b.Author!.Name), null, false);
        AssertAgree(b => b.Author!.Active == true, null, false);

        if (Environment.Version.Major < 10)
            return;

        AssertAgree(b => !(b.Author!.Rank > 5), null, false);
        AssertAgree(b => b.Author!.Active && b.Author!.Rank > 0, null, false);
        AssertAgree(b => !(b.Author!.Active && b.Author!.Rank > 0), null, false);
        AssertAgree(b => !b.Author!.Active && b.Author!.Rank > 0, null, false);
    }

    // A bool column read through the missing navigation is NULL, and stays so through NOT and an OR that is not true.
    [Fact]
    public void A_Bool_Value_Through_A_Missing_Link_Should_Stay_Null_As_In_Sqlite()
    {
        AssertAgree(b => b.Author!.Active, null, false, true);
        AssertAgree(b => !b.Author!.Active, null, false);
        AssertAgree(b => !b.Author!.Active || b.Author!.Rank > 100, null, false);
        AssertAgree(b => b.Author!.Active || b.Author!.Bonus == null, null, false);
    }

    // A bool key that reads no link is sent to the provider as it is: no null ordering term.
    [Fact]
    public void A_Bool_Predicate_That_Reads_No_Link_Should_Be_Sent_As_It_Is()
    {
        using LibraryContext context = new(_options);

        context.Books.WithSpecification(new QuerySpecification<Book>().OrderBy(b => b.Price > 3 && b.Id != 2)).ToQueryString()
            .ShouldBe(context.Books.OrderBy(b => b.Price > 3 && b.Id != 2).ToQueryString());
    }

    // FQ14
    [Fact]
    public void A_Conditional_Whose_Test_Reads_Through_A_Missing_Link_Should_Agree_With_Sqlite()
    {
        AssertAgree(b => b.Author!.Rank > 0 ? 1 : 2, 1);
        AssertAgree(b => b.Author!.Active ? 1 : 2, 1);
        AssertAgree(b => !b.Author!.Active ? 1 : 2, 1);
        AssertAgree(b => b.Author!.Rank > 5 ? (b.Author!.Name.StartsWith("A") ? 1 : 2) : 3, 1, 2);
        AssertAgree(b => b.Author!.Bonus == null ? 1 : 2, 1);
        AssertAgree(b => b.Author!.Name == null ? 1 : 2, 1);
        AssertAgree(b => b.Author!.Rank > 0 ? b.Author!.Rank : -1, -1, 3);
        AssertAgree(b => b.Author!.Rank > 0 ? b.Author!.Name : "z", null, "Bob");
        AssertAgree(b => b.Author!.Active && b.Author!.Rank > 0 ? 1 : 2, 1);
        AssertAgree(b => !b.Author!.Active || b.Author!.Rank > 100 ? 1 : 2, 1);

        if (Environment.Version.Major >= 10)
            AssertAgree(b => !(b.Author!.Rank > 5) ? 1 : 2, 1);
    }

    // A test that negates an ordering comparison is sent as NOT (a > b), unknown when a value is null, so the else branch
    // is taken; a test that negates an && of comparisons is given as in C# on EF Core 10 and 11.
    [Fact]
    public void A_Negated_Comparison_Test_Through_A_Missing_Link_Should_Agree_With_Sqlite()
    {
        AssertAgree(b => !(b.Author!.Bonus > 1) ? 1 : 2, 1);
        AssertAgree(b => !(b.Author!.Rank <= 5) ? 1 : 2, 1);

        if (Environment.Version.Major >= 10)
            AssertAgree(b => !(b.Author!.Rank > 0 && b.Author!.Rank < 100) ? 1 : 2, 1);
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
