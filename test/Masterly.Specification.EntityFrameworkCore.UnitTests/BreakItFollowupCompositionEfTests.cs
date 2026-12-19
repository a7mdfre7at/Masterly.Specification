using Microsoft.Data.Sqlite;

namespace Masterly.Specification.EntityFrameworkCore.UnitTests;

/// <summary>
/// break-it follow-ups, composition lane (FC5, composition Low F4): a threshold whose criterion asks a specification
/// about a value that does not come from the row translates, as the criterion does on its own. Adapted from the
/// pass-6 attacker test BreakItP6ComposeDetectorEfTests.Threshold_With_A_Criterion_That_Asks_A_Specification_About_The_Current_User_Should_Translate.
/// </summary>
public sealed class BreakItFollowupCompositionEfTests : IDisposable
{
    public sealed class Category
    {
        public int Id { get; set; }
        public string Name { get; set; } = "";
        public int Rank { get; set; }
        public int? ParentId { get; set; }
        public Category? Parent { get; set; }
        public List<Category> Children { get; set; } = [];
    }

    public sealed class CategoryContext(DbContextOptions<CategoryContext> options) : DbContext(options)
    {
        public DbSet<Category> Categories => Set<Category>();

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            modelBuilder.Entity<Category>().HasOne(c => c.Parent).WithMany(c => c.Children).HasForeignKey(c => c.ParentId);
        }
    }

    private sealed class User
    {
        public bool IsAdmin { get; init; }
    }

    private readonly SqliteConnection _connection = new("DataSource=:memory:");
    private readonly DbContextOptions<CategoryContext> _options;

    public BreakItFollowupCompositionEfTests()
    {
        _connection.Open();
        _options = new DbContextOptionsBuilder<CategoryContext>().UseSqlite(_connection).EnableServiceProviderCaching(false).Options;

        using CategoryContext setup = new(_options);
        setup.Database.EnsureCreated();
        setup.AddRange(
            new Category { Name = "A", Rank = 10, Children = [new() { Name = "A1", Rank = 1 }] },
            new Category { Name = "B", Rank = 10, Children = [new() { Name = "B1", Rank = 7, Children = [new() { Name = "B11", Rank = 6 }] }] },
            new Category { Name = "C", Rank = 2, Children = [new() { Name = "C1", Rank = 9 }] });
        setup.SaveChanges();
    }

    public void Dispose() => _connection.Dispose();

    private static List<string> Run(CategoryContext context, ISpecification<Category> specification) =>
        context.Categories.Where(specification).Select(c => c.Name).ToList().Order().ToList();

    [Fact]
    public void Threshold_With_A_Criterion_That_Asks_A_Specification_About_The_Current_User_Should_Translate()
    {
        User user = new() { IsAdmin = true };
        ISpecification<User> admin = Spec.Where<User>(u => u.IsAdmin);
        ISpecification<Category> visibleRoot = Spec.Where<Category>(c => c.ParentId == null && admin.IsSatisfiedBy(user));

        Scorecard<Category> scorecard = Scorecard.For<Category>()
            .Add(c => c.Rank > 5, 10, "Ranks high")
            .Add(visibleRoot, 5, "Root, for an administrator");

        using CategoryContext context = new(_options);

        // Controls: the criterion translates on its own, and so does the score.
        Run(context, visibleRoot).ShouldBe(["A", "B", "C"]);
        context.Categories.OrderByDescending(scorecard.ToExpression()).ThenBy(c => c.Name).Select(c => c.Name).First().ShouldBe("A");

        Run(context, scorecard.AtLeast(15)).ShouldBe(["A", "B"]);
    }
}
