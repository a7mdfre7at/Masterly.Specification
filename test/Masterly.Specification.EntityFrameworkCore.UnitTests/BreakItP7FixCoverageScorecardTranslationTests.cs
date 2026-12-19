using Microsoft.Data.Sqlite;

namespace Masterly.Specification.EntityFrameworkCore.UnitTests;

/// <summary>
/// Neighbours of the scorecard guard fixes of pass 7: criteria that hand no object of the entity type to code of
/// the user's stay as written inside a threshold and translate.
/// </summary>
public sealed class BreakItP7FixCoverageScorecardTranslationTests : IDisposable
{
    public class Owner
    {
        public int Id { get; set; }
        public string Name { get; set; } = "";
        public int? Score { get; set; }
        public List<Pet> Pets { get; set; } = [];
    }

    public class Pet
    {
        public int Id { get; set; }
        public string Name { get; set; } = "";
        public int OwnerId { get; set; }
    }

    public static class Sql
    {
        public static string TypeOf(object? value) => throw new InvalidOperationException("translated only");
    }

    public sealed class OwnerContext(DbContextOptions<OwnerContext> options) : DbContext(options)
    {
        public DbSet<Owner> Owners => Set<Owner>();

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            modelBuilder.Entity<Owner>().Property<int>("Rank");
            modelBuilder.HasDbFunction(typeof(Sql).GetMethod(nameof(Sql.TypeOf))!, function =>
            {
                function.HasName("typeof").IsBuiltIn();
                function.HasParameter("value").HasStoreType("INTEGER");
            });
        }
    }

    private readonly SqliteConnection _connection = new("DataSource=:memory:");
    private readonly DbContextOptions<OwnerContext> _options;

    public BreakItP7FixCoverageScorecardTranslationTests()
    {
        _connection.Open();
        _options = new DbContextOptionsBuilder<OwnerContext>().UseSqlite(_connection).EnableServiceProviderCaching(false).Options;

        using OwnerContext setup = new(_options);
        setup.Database.EnsureCreated();
        Owner a = new() { Name = "A", Score = 3, Pets = [new Pet { Name = "Rex" }] };
        Owner b = new() { Name = "B", Pets = [new Pet { Name = "Tom" }] };
        Owner c = new() { Name = "C", Score = 1 };
        setup.AddRange(a, b, c);
        setup.Entry(a).Property("Rank").CurrentValue = 7;
        setup.Entry(b).Property("Rank").CurrentValue = 7;
        setup.Entry(c).Property("Rank").CurrentValue = 2;
        setup.SaveChanges();
    }

    public void Dispose() => _connection.Dispose();

    [Fact]
    public void Threshold_Over_EF_Property_A_Boxed_Nullable_Column_And_Navigations_Should_Translate()
    {
        Scorecard<Owner> scorecard = Scorecard.For<Owner>()
            .Add(o => EF.Property<int>(o, "Rank") > 5, 10, "Ranks high")
            .Add(o => Sql.TypeOf(o.Score) == "integer", 5, "Scored")
            .Add(o => o.Pets.Any(p => p.Name.StartsWith("R")), 5, "Has a dog")
            .Add(o => o.Name.ToLower() == "a", 5, "Named a");
        ISpecification<Owner> threshold = scorecard.AtLeast(25);

        using OwnerContext context = new(_options);

        threshold.ToExpression().ToString().ShouldNotContain("Ask");
        context.Owners.Where(threshold).Select(o => o.Name).ToList().ShouldBe(["A"]);
    }
}
