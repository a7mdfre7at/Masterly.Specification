using System.Linq.Expressions;
using Microsoft.Data.Sqlite;

namespace Masterly.Specification.EntityFrameworkCore.UnitTests;

/// <summary>
/// Follow-ups of FQ6 and FQ7 (FQ8 to FQ12): sort keys that must order and page the same rows in memory as on SQLite.
/// What SQLite gives, checked through EF Core 8, 10 and 11, for a book without an author unless stated:
/// <list type="bullet">
/// <item>a count, sum, Any, All or Contains of a collection through a chain of Where, Select, OrderBy, Take, Skip,
/// Distinct or AsQueryable is 0, false or true;</item>
/// <item>MAX, MIN and AVG of no rows are NULL, also for an author who exists and has none;</item>
/// <item><c>b.Author!.Bonus ?? 0</c> is 0;</item>
/// <item>Contains of a navigation or of a primitive collection is false;</item>
/// <item>the Count property and Count() of a primitive collection are NULL (json_array_length of NULL), while
/// LongCount() is 0; Any() of one is false on EF Core 10 and 11, NULL on EF Core 8.</item>
/// </list>
/// A bool sorts false before true, as in .NET.
/// </summary>
public sealed class BreakItFollowup2QueryFollowupTests : IDisposable
{
    private readonly SqliteConnection _connection = new("DataSource=:memory:");
    private readonly DbContextOptions<LibraryContext> _options;

    public BreakItFollowup2QueryFollowupTests()
    {
        _connection.Open();
        _options = new DbContextOptionsBuilder<LibraryContext>().UseSqlite(_connection).Options;

        using LibraryContext seed = new(_options);
        seed.Database.EnsureCreated();
        Author ann = new()
        {
            Id = 1, Name = "Ann", Bonus = 5, Active = true, Key = Guid.Parse("00000000-0000-0000-0000-000000000002"), Tags = ["x", "y"]
        };
        Author bob = new() { Id = 2, Name = "Bob", Key = Guid.Parse("10000000-0000-0000-0000-000000000001") };
        ann.Awards.AddRange([new Award { Id = 1, Points = 4 }, new Award { Id = 2, Points = 8 }]);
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

    // FQ8
    [Fact]
    public void A_Chained_Aggregate_Through_An_Optional_Navigation_Should_Agree_With_Sqlite()
    {
        AssertAgree(b => b.Author!.Books.Where(x => x.Price > 0).Count(), null, 0, 1);
        AssertAgree(b => b.Author!.Books.Select(x => x.Price).Sum(), null, -2, 0);
        AssertAgree(b => b.Author!.Books.OrderBy(x => x.Price).Take(1).Count(), null, 0);
        AssertAgree(b => b.Author!.Books.Select(x => x.Price).Distinct().Count(), null, 0, 1);
        AssertAgree(b => b.Author!.Books.Skip(1).Any());
        AssertAgree(b => b.Author!.Books.Where(x => x.Price > 0).All(x => x.Price > 3));
    }

    // FQ9: Bob exists and has no awards.
    [Fact]
    public void Max_Min_And_Average_Of_No_Rows_Should_Agree_With_Sqlite()
    {
        AssertAgree(b => b.Author!.Awards.Max(x => x.Points), null, 4, 8);
        AssertAgree(b => b.Author!.Awards.Min(x => x.Points), null, 4);
        AssertAgree(b => b.Author!.Awards.Average(x => x.Points), null, 6.0);
        AssertAgree(b => b.Author!.Awards.Select(x => x.Points).Max(), null, 4);
        AssertAgree(b => b.Author!.Awards.Where(x => x.Points > 5).Max(x => x.Points), null, 8);
    }

    // FQ10
    [Fact]
    public void Seeking_A_Nullable_Key_Without_Comparison_Operators_Should_Agree_With_Sqlite()
    {
        AssertAgree(b => b.Author!.Active, null, false, true);
        AssertAgree(b => b.Author!.Books.Any(x => x.Price > 5), null, false, true);
        AssertAgree(b => b.Author!.Key, null, Guid.Parse("00000000-0000-0000-0000-000000000002"));
    }

    // FQ11
    [Fact]
    public void A_Coalesce_Over_A_Missing_Link_Should_Agree_With_Sqlite()
    {
        AssertAgree(b => b.Author!.Bonus ?? 0, 0, 4);
        AssertAgree(b => b.Author!.Name ?? "", null, "", "Ann");
    }

    // FQ12
    [Fact]
    public void Contains_And_Queryable_Aggregates_Through_An_Optional_Navigation_Should_Agree_With_Sqlite()
    {
        AssertAgree(b => b.Author!.Tags.Contains("x"), null, false);
        AssertAgree(b => b.Author!.Books.Select(x => x.Price).Contains(7), null, false);
        AssertAgree(b => b.Author!.Books.AsQueryable().Count(), null, 0, 1);
        AssertAgree(b => b.Author!.Books.AsQueryable().Where(x => x.Price > 0).Count(), null, 0);
    }

    // A string is not a collection: its Contains is instr(...) > 0, NULL without the link.
    [Fact]
    public void A_String_Contains_Through_A_Missing_Link_Should_Agree_With_Sqlite() =>
        AssertAgree(b => b.Author!.Name.Contains("n"), null, false);

    // The Count of a primitive collection is NULL in SQL without the link, unlike that of a navigation.
    [Fact]
    public void Aggregates_Of_A_Primitive_Collection_Through_An_Optional_Navigation_Should_Agree_With_Sqlite()
    {
        AssertAgree(b => b.Author!.Tags.Count, null, 0);
        AssertAgree(b => b.Author!.Tags.Count(), null, 0);
        AssertAgree(b => b.Author!.Tags.LongCount(), null, 0L);
        AssertAgree(b => b.Author!.Tags.Where(t => t != "z").Count(), null, 0);

        // EF Core 8 translates Any() of a primitive collection to json_array_length(...) > 0, which is NULL without the link.
        if (Environment.Version.Major >= 10)
            AssertAgree(b => b.Author!.Tags.Any(), null, false);
    }

    // Orders by the key in both directions, then seeks after each position, against the database and in memory over
    // the same rows loaded with their navigations.
    private void AssertAgree<TKey>(Expression<Func<Book, TKey>> key, params object?[] afters)
    {
        using LibraryContext context = new(_options);
        List<Book> loaded = [.. context.Books.Include(b => b.Author).ThenInclude(a => a!.Books)];
        _ = context.Authors.Include(a => a.Awards).ToList();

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

        public Guid Key { get; set; }

        public List<string> Tags { get; set; } = [];

        public List<Book> Books { get; set; } = [];

        public List<Award> Awards { get; set; } = [];
    }

    public sealed class Award
    {
        public int Id { get; set; }

        public int Points { get; set; }

        public int AuthorId { get; set; }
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
            modelBuilder.Entity<Award>().Property(a => a.Id).ValueGeneratedNever();
        }
    }
}
