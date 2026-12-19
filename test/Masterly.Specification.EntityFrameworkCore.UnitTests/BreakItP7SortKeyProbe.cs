using System.Linq.Expressions;
using System.Text;
using Microsoft.Data.Sqlite;

namespace Masterly.Specification.EntityFrameworkCore.UnitTests;

/// <summary>
/// break-it p7 (query-sort-keys): the shared model and comparison harness. Orders by a key in both directions and seeks
/// after every key value the database reports (and null), on SQLite and in memory over the same loaded rows.
/// </summary>
public sealed class P7Library : IDisposable
{
    private readonly SqliteConnection _connection = new("DataSource=:memory:");
    public DbContextOptions<LibraryContext> Options { get; }

    public P7Library()
    {
        _connection.Open();
        Options = new DbContextOptionsBuilder<LibraryContext>().UseSqlite(_connection).Options;

        using LibraryContext seed = new(Options);
        seed.Database.EnsureCreated();
        Publisher p1 = new() { Id = 1, Name = "Pub1", Rank = 2, Level = Level.High };
        Publisher p2 = new() { Id = 2, Name = "Pub2", Rank = 9 };
        Author ann = new()
        {
            Id = 1, Name = "Ann", Nick = "Zed", Bonus = 5, Active = true, Rank = 10, Score = 1.5, Level = Level.Mid,
            Joined = new DateTime(2020, 1, 2), Publisher = p1, Tags = ["x", "y"]
        };
        Author bob = new() { Id = 2, Name = "Bob", Rank = 3, Score = -2.5, Level = Level.High, Joined = new DateTime(2019, 5, 6) };
        Author cy = new()
        {
            Id = 3, Name = "Cy", Nick = "", Bonus = -2, Active = true, Rank = -4, Score = 0, Level = Level.Low,
            Joined = new DateTime(2021, 7, 8), Publisher = p2, Tags = ["z"]
        };
        ann.Awards.AddRange([new Award { Id = 1, Points = 4 }, new Award { Id = 2, Points = 8 }]);
        cy.Awards.Add(new Award { Id = 3, Points = -1 });
        seed.AddRange(p1, p2, ann, bob, cy);
        Book b1 = new() { Id = 1, Price = 4, Title = "b1" };
        Book b2 = new() { Id = 2, Price = 7, Title = "b2", Author = bob, Editor = ann, Bonus = 3, Flag = true };
        Book b3 = new() { Id = 3, Price = -5, Title = "b3", Author = ann, Flag = true };
        Book b4 = new() { Id = 4, Price = 3, Title = "b4", Author = ann, Editor = bob, Bonus = 0 };
        Book b5 = new() { Id = 5, Price = 1, Title = "b5", Editor = cy, Bonus = -1, Flag = true };
        Book b6 = new() { Id = 6, Price = 0, Title = "b6", Author = cy, Editor = cy, Bonus = 9 };
        Book b7 = new() { Id = 7, Price = 6, Title = "b7", Bonus = 2, Flag = true };
        b1.Reviews.Add(new Review { Id = 1, Score = 3 });
        b2.Reviews.AddRange([new Review { Id = 2, Score = 5, Reviewer = ann }, new Review { Id = 3, Score = 1 }]);
        b3.Reviews.Add(new Review { Id = 4, Score = 2, Reviewer = bob });
        seed.AddRange(b1, b2, b3, b4, b5, b6, b7);
        seed.SaveChanges();
    }

    public void Dispose() => _connection.Dispose();

    public List<string> Problems { get; } = [];

    public void Finish(string name)
    {
        string path = Path.Combine(AppContext.BaseDirectory, $"p7-{name}.txt");
        File.WriteAllText(path, string.Join(Environment.NewLine, Problems));
        Problems.ShouldBeEmpty();
    }

    public string Sql<TKey>(Expression<Func<Book, TKey>> key)
    {
        using LibraryContext context = new(Options);
        return context.Books.WithSpecification(new QuerySpecification<Book>().OrderBy(key)).ToQueryString();
    }

    public bool SentAsItIs<TKey>(Expression<Func<Book, TKey>> key)
    {
        using LibraryContext context = new(Options);
        return context.Books.WithSpecification(new QuerySpecification<Book>().OrderBy(key)).ToQueryString()
            == context.Books.OrderBy(key).ToQueryString();
    }

    private List<Book> Loaded(LibraryContext context)
    {
        List<Book> loaded = [.. context.Books];
        _ = context.Authors.ToList();
        _ = context.Publishers.ToList();
        _ = context.Awards.ToList();
        _ = context.Reviews.ToList();
        return loaded;
    }

    private static QuerySpecification<Book> Ordered<TKey>(Expression<Func<Book, TKey>> key, bool descending) =>
        descending ? new QuerySpecification<Book>().OrderByDescending(key) : new QuerySpecification<Book>().OrderBy(key);

    /// <summary>The ids as SQLite orders them by the key, then by id.</summary>
    public List<int> DbOrder<TKey>(Expression<Func<Book, TKey>> key, bool descending = false)
    {
        using LibraryContext context = new(Options);
        return context.Books.WithSpecification(Ordered(key, descending).ThenBy(b => b.Id)).Select(b => b.Id).ToList();
    }

    /// <summary>The ids as Evaluate orders the loaded rows by the key, then by id.</summary>
    public List<int> MemoryOrder<TKey>(Expression<Func<Book, TKey>> key, bool descending = false)
    {
        using LibraryContext context = new(Options);
        return Ordered(key, descending).ThenBy(b => b.Id).Evaluate(Loaded(context)).Select(b => b.Id).ToList();
    }

    /// <summary>The ids, sorted, of the keyset page after a key on SQLite.</summary>
    public List<int> DbAfter<TKey>(Expression<Func<Book, TKey>> key, object? after, bool descending = false)
    {
        using LibraryContext context = new(Options);
        return context.Books.WithSpecification(Ordered(key, descending).Page(new KeysetPage(after, 100))).Select(b => b.Id).ToList().Order().ToList();
    }

    /// <summary>The ids, sorted, of the keyset page after a key in memory.</summary>
    public List<int> MemoryAfter<TKey>(Expression<Func<Book, TKey>> key, object? after, bool descending = false)
    {
        using LibraryContext context = new(Options);
        return Ordered(key, descending).Page(new KeysetPage(after, 100)).Evaluate(Loaded(context)).Select(b => b.Id).Order().ToList();
    }

    public void Probe<TKey>(Expression<Func<Book, TKey>> key, bool expectAsIs = false, params object?[] extraAfters)
    {
        using LibraryContext context = new(Options);
        List<Book> loaded = [.. context.Books];
        _ = context.Authors.ToList();
        _ = context.Publishers.ToList();
        _ = context.Awards.ToList();
        _ = context.Reviews.ToList();

        StringBuilder log = new();
        void Problem(string text) => log.AppendLine("    " + text);

        List<object?> afters = [null, .. extraAfters];
        try
        {
            Expression<Func<Book, object?>> boxed = Expression.Lambda<Func<Book, object?>>(Expression.Convert(key.Body, typeof(object)), key.Parameters);
            foreach (object? value in context.Books.Select(boxed).ToList())
            {
                if (value is not null && !afters.Contains(value))
                    afters.Add(value);
            }
        }
        catch (Exception exception)
        {
            Problem($"(db key values not read: {exception.GetType().Name}: {First(exception.Message)})");
        }

        try
        {
            if (expectAsIs && !SentAsItIs(key))
                Problem("NOT SENT AS IT IS: " + Sql(key).Replace(Environment.NewLine, " "));
        }
        catch (Exception exception)
        {
            Problem($"sql not built: {exception.GetType().Name}: {First(exception.Message)}");
        }

        foreach (bool descending in new[] { false, true })
        {
            QuerySpecification<Book> Ordered() =>
                descending ? new QuerySpecification<Book>().OrderByDescending(key) : new QuerySpecification<Book>().OrderBy(key);

            string? db = Try(() => context.Books.WithSpecification(Ordered().ThenBy(b => b.Id)).Select(b => b.Id).ToList());
            string? natural = Try(() => (descending ? context.Books.OrderByDescending(key) : context.Books.OrderBy(key)).ThenBy(b => b.Id).Select(b => b.Id).ToList());
            string? memory = Try(() => Ordered().ThenBy(b => b.Id).Evaluate(loaded).Select(b => b.Id).ToList());
            if (db != memory)
                Problem($"ORDER {(descending ? "desc" : "asc")}: db [{db}] memory [{memory}]");
            if (db != natural)
                Problem($"ORDER {(descending ? "desc" : "asc")}: spec on db [{db}] but EF's own OrderBy [{natural}]");

            foreach (object? after in afters)
            {
                string? dbPage = Try(() => context.Books.WithSpecification(Ordered().Page(new KeysetPage(after, 100))).Select(b => b.Id).ToList().Order().ToList());
                string? memoryPage = Try(() => Ordered().Page(new KeysetPage(after, 100)).Evaluate(loaded).Select(b => b.Id).Order().ToList());
                if (dbPage != memoryPage)
                    Problem($"SEEK {(descending ? "desc" : "asc")} after {after ?? "null"}: db [{dbPage}] memory [{memoryPage}]");
            }
        }

        if (log.Length > 0)
            Problems.Add($"{key}{Environment.NewLine}{log}");
    }

    private static string First(string message) => message.Split('\n')[0].Trim();

    private static string Try(Func<List<int>> ids)
    {
        try
        {
            return string.Join(",", ids());
        }
        catch (Exception exception)
        {
            return $"THROWS {exception.GetType().Name}: {First(exception.Message)}";
        }
    }

    public enum Level
    {
        Low,
        Mid,
        High
    }

    public sealed class Publisher
    {
        public int Id { get; set; }

        public string Name { get; set; } = "";

        public int Rank { get; set; }

        public Level? Level { get; set; }
    }

    public sealed class Author
    {
        public int Id { get; set; }

        public string Name { get; set; } = "";

        public string? Nick { get; set; }

        public int? Bonus { get; set; }

        public bool Active { get; set; }

        public int Rank { get; set; }

        public double Score { get; set; }

        public Level Level { get; set; }

        public DateTime Joined { get; set; }

        public List<string> Tags { get; set; } = [];

        public List<Book> Books { get; set; } = [];

        public List<Award> Awards { get; set; } = [];

        public int? PublisherId { get; set; }

        public Publisher? Publisher { get; set; }
    }

    public sealed class Award
    {
        public int Id { get; set; }

        public int Points { get; set; }

        public int AuthorId { get; set; }
    }

    public sealed class Review
    {
        public int Id { get; set; }

        public int Score { get; set; }

        public int BookId { get; set; }

        public int? ReviewerId { get; set; }

        public Author? Reviewer { get; set; }
    }

    public sealed class Book
    {
        public int Id { get; set; }

        public int Price { get; set; }

        public string Title { get; set; } = "";

        public int? Bonus { get; set; }

        public bool Flag { get; set; }

        public int? AuthorId { get; set; }

        public Author? Author { get; set; }

        public int? EditorId { get; set; }

        public Author? Editor { get; set; }

        public List<Review> Reviews { get; set; } = [];
    }

    public sealed class LibraryContext(DbContextOptions<LibraryContext> options) : DbContext(options)
    {
        public DbSet<Book> Books => Set<Book>();

        public DbSet<Author> Authors => Set<Author>();

        public DbSet<Publisher> Publishers => Set<Publisher>();

        public DbSet<Award> Awards => Set<Award>();

        public DbSet<Review> Reviews => Set<Review>();

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            modelBuilder.Entity<Author>().Property(a => a.Id).ValueGeneratedNever();
            modelBuilder.Entity<Book>().Property(b => b.Id).ValueGeneratedNever();
            modelBuilder.Entity<Award>().Property(a => a.Id).ValueGeneratedNever();
            modelBuilder.Entity<Publisher>().Property(a => a.Id).ValueGeneratedNever();
            modelBuilder.Entity<Review>().Property(a => a.Id).ValueGeneratedNever();
            modelBuilder.Entity<Book>().HasOne(b => b.Author).WithMany(a => a.Books).HasForeignKey(b => b.AuthorId);
            modelBuilder.Entity<Book>().HasOne(b => b.Editor).WithMany().HasForeignKey(b => b.EditorId);
        }
    }
}
