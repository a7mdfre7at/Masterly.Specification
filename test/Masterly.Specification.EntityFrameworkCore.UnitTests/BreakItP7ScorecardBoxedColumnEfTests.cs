using Microsoft.Data.Sqlite;

namespace Masterly.Specification.EntityFrameworkCore.UnitTests;

/// <summary>
/// break-it pass 7, scorecard-memoize: a criterion that hands a value-type COLUMN to a database function whose
/// parameter is typed <see cref="object"/>. The boxed value cannot be the entity, yet the threshold guards the
/// criterion, and the query no longer translates.
/// </summary>
public sealed class BreakItP7ScorecardBoxedColumnEfTests : IDisposable
{
    public sealed class Document
    {
        public int Id { get; set; }
        public string Name { get; set; } = "";
        public int Rank { get; set; }
        public string? Payload { get; set; }
    }

    public static class Json
    {
        // Stands for a mapped function with an object parameter: translated, never run.
        public static string TypeOf(object? value) => throw new InvalidOperationException("translated only");
    }

    public sealed class DocumentContext(DbContextOptions<DocumentContext> options) : DbContext(options)
    {
        public DbSet<Document> Documents => Set<Document>();

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            modelBuilder.HasDbFunction(typeof(Json).GetMethod(nameof(Json.TypeOf))!, function =>
            {
                function.HasName("typeof").IsBuiltIn();
                function.HasParameter("value").HasStoreType("INTEGER");
            });
        }
    }

    private readonly SqliteConnection _connection = new("DataSource=:memory:");
    private readonly DbContextOptions<DocumentContext> _options;

    public BreakItP7ScorecardBoxedColumnEfTests()
    {
        _connection.Open();
        _options = new DbContextOptionsBuilder<DocumentContext>().UseSqlite(_connection).EnableServiceProviderCaching(false).Options;

        using DocumentContext setup = new(_options);
        setup.Database.EnsureCreated();
        setup.AddRange(
            new Document { Name = "A", Rank = 7, Payload = "{}" },
            new Document { Name = "B", Rank = 7 },
            new Document { Name = "C", Rank = 2, Payload = "{}" });
        setup.SaveChanges();
    }

    public void Dispose() => _connection.Dispose();

    [Fact]
    public void Threshold_With_A_Criterion_That_Hands_A_Column_To_A_Function_Taking_Object_Should_Translate()
    {
        Scorecard<Document> scorecard = Scorecard.For<Document>()
            .Add(d => d.Rank > 5, 10, "Ranks high")
            .Add(d => Json.TypeOf(d.Rank) == "integer", 5, "Has an integer rank");
        ISpecification<Document> threshold = scorecard.AtLeast(15);

        using DocumentContext context = new(_options);

        // The criterion translates on its own, and so does the score.
        context.Documents.Where(d => Json.TypeOf(d.Rank) == "integer").Select(d => d.Name).ToList().Order().ToList().ShouldBe(["A", "B", "C"]);
        scorecard.Rank(context.Documents).Select(d => d.Name).First().ShouldBe("A");

        context.Documents.Where(threshold).Select(d => d.Name).ToList().Order().ToList().ShouldBe(["A", "B"]);
        threshold.ToExpression().ToString().ShouldNotContain("Ask");
    }
}
